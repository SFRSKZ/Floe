"""Compiles every WPF pixel shader of the dock (and the active icon's film studies) once, so it never runs the HLSL compiler on its UI thread.

Run after editing any src/Floe.App/Effects/**/*.hlsl:  python tools/compile-shaders.py
Writes src/Floe.App/Effects/ShaderCache/<key>.cso, keyed like Floe.Core.Services.ShaderKey.
"""
import ctypes
import glob
import hashlib
import os
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Floe.App", "Effects")
OUT = os.path.join(ROOT, "ShaderCache")
TARGETS = (b"ps_3_0", b"ps_2_0")

d3d = ctypes.WinDLL("d3dcompiler_47.dll")
compile_ = d3d.D3DCompile
compile_.argtypes = [ctypes.c_char_p, ctypes.c_size_t, ctypes.c_char_p, ctypes.c_void_p, ctypes.c_void_p,
                     ctypes.c_char_p, ctypes.c_char_p, ctypes.c_uint, ctypes.c_uint,
                     ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(ctypes.c_void_p)]
compile_.restype = ctypes.c_long
blob_ptr = ctypes.WINFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)
blob_size = ctypes.WINFUNCTYPE(ctypes.c_size_t, ctypes.c_void_p)
release = ctypes.WINFUNCTYPE(ctypes.c_ulong, ctypes.c_void_p)


def method(obj, index, proto):
    vtable = ctypes.cast(obj, ctypes.POINTER(ctypes.POINTER(ctypes.c_void_p)))[0]
    return proto(vtable[index])


def blob_bytes(blob):
    ptr = method(blob, 3, blob_ptr)(blob)
    size = method(blob, 4, blob_size)(blob)
    return ctypes.string_at(ptr, size)


def key(source, target):
    return hashlib.sha256(source.replace(b"\r", b"") + b"|" + target).hexdigest()[:16]


os.makedirs(OUT, exist_ok=True)
# the key is a hash of the source and profile, so a blob already on disk is still right; only what changed is
# compiled, and whatever nothing asked for is removed at the end. --all compiles everything again.
FORCE = "--all" in sys.argv
wanted = set()

def compile_one(source, target, label):
    """Writes the blob for one source and profile; False when this profile can't hold the shader."""
    name = key(source, target) + ".cso"
    path = os.path.join(OUT, name)
    wanted.add(name)
    if not FORCE and os.path.exists(path):
        return True
    code, errors = ctypes.c_void_p(), ctypes.c_void_p()
    # same call as ShaderCompiler.CompileBytes: entry main, optimization level 3
    hr = compile_(source, len(source), b"MetalRim.hlsl", None, None, b"main", target, 1 << 15, 0,
                  ctypes.byref(code), ctypes.byref(errors))
    if errors.value:
        text = blob_bytes(errors).decode("utf-8", "replace")
        method(errors, 2, release)(errors)
        if hr >= 0 and "X3571" in text:
            # pow() of a negative base: undefined on the GPU, shows as black or see-through bands
            print(f"WARNING {label} {target.decode()}: pow of a possibly negative base (X3571)")
    if hr < 0 or not code.value:
        return False  # this profile can't hold the shader; the dock never asks for it there
    with open(path, "wb") as f:
        f.write(blob_bytes(code))
    method(code, 2, release)(code)
    print(f"{label:40s} {target.decode()}")
    return True


def text(path):
    data = open(path, "rb").read()
    return data[3:] if data.startswith(BOM) else data


BOM = bytes((0xEF, 0xBB, 0xBF))
NL = bytes((0x0A,))


# shaders with a SMOKE_STYLE are built once per style, the define put in front as SmokeEffect and IconLab.Source do
STYLES = (1, 2, 3)
# the song card's cover is one file in four parts; CoverEffect puts the define in front
PARTS = (1, 2, 3, 4)
# and its intros are one file in four
INTROS = (1, 2, 3, 4)


def styled(source):
    if b"COVER_PART" in source:
        return [(f".{n}", b"#define COVER_PART %d" % n + NL + source) for n in PARTS]
    if b"INTRO_PART" in source:
        return [(f".{n}", b"#define INTRO_PART %d" % n + NL + source) for n in INTROS]
    if b"SMOKE_STYLE" not in source:
        return [("", source)]
    return [(f".{n}", b"#define SMOKE_STYLE %d" % n + NL + source) for n in STYLES]


written = 0
for path in sorted(glob.glob(os.path.join(ROOT, "**", "*.hlsl"), recursive=True)):
    source = open(path, "rb").read()
    if os.path.basename(path).startswith(("F11", "F18")):
        continue  # studies, compiled with their head and foot below
    for target in TARGETS:
        for suffix, variant in styled(source):
            written += compile_one(variant, target, os.path.relpath(path, ROOT) + suffix)

# The active icon's film studies are compiled from Lab.Head + Fxx + Lab.Foot (IconLab.Source); the dock only
# runs them as ps_3_0. Built here too, or the first time a theme picks one the dock freezes for seconds.
LAB = os.path.join(ROOT, "ActiveIcon", "Lab")
head, foot = text(os.path.join(LAB, "Lab.Head.hlsl")), text(os.path.join(LAB, "Lab.Foot.hlsl"))
studies = 0
for path in sorted(glob.glob(os.path.join(LAB, "*.hlsl"))):
    name = os.path.basename(path)[:-5]
    if name.startswith("Lab."):
        continue
    for suffix, variant in styled(head + NL + text(path) + NL + foot):
        if compile_one(variant, b"ps_3_0", "study " + name + suffix):
            written += 1
            studies += 1
        else:
            print(f"study {name}{suffix} does not fit ps_3_0; the dock falls back to neon for it")

for old in glob.glob(os.path.join(OUT, "*.cso")):
    if os.path.basename(old) not in wanted:
        os.remove(old)
print(f"{written} shaders ({studies} studies)")
