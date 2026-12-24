Parts and pictures of the time machine visualizer (src/Floe.App/Effects/Gpu/TimeMachine).

- parts.py: run in Blender 5 (blender -b --factory-startup -P parts.py), writes parts.bin.gz.
- env.py: prefilters the room (Poly Haven monochrome_studio_02, CC0) and shrinks the brass sheet (ambientCG Metal007, CC0).
- marks.py: the numerals and months on the counter drums.

The scripts write to Y:/temp/ai/zaman; copy the results next to TimeMachine.hlsl.
