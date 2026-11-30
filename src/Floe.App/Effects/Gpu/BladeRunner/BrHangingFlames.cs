namespace Floe.App.Effects.Gpu.BladeRunner;

/// <summary>
/// 04 — the hanging flames (4K take, 5.0–7.3 s): a molten band along the top of the strip, salmon-pink with hot beads,
/// magenta at its lower edge, scratched with dust. Below it a field of blue light, deep blue high up, brightening to blue
/// and cyan toward the foot, and standing in it a row of small dark gas flames hanging off the band: a thin root at the
/// band, a belly just below it, then an asymmetrical taper — one flank fuller than the other, the main tip bent aside and
/// a thinner forked tongue running past it — with a short lick on the spare flank.
/// The blue light is the sound: each stretch of it rises from the foot as high as its band and burns brighter; the band
/// glows with the level and flares on a kick. In silence the blue sinks and the silhouettes stand in the dark.
/// Each flame is its own slice of the spectrum: a short ember when the music is low, a long forked gas flame when it
/// swells, whose belly billows and whose tails whip in the draft.
/// </summary>
public sealed class BrHangingFlames : BrScene
{
    protected override (float Bloom, float Streak, float Chroma, float Grain) Film => (.3f, .06f, .35f, .07f);
    protected override (float Erode, float Grille, float Mottle, float Dust) Material => (0f, .08f, .15f, .04f);

    public BrHangingFlames() : base(Body, 0, Hex(0xFF6A2A), Hex(0xFF5FA8), Hex(0x1C2EFF), Hex(0x6FA8FF), Hex(0xFFF0E0)) { }

    private const string Body = """
        float3 Scene(float2 p)
        {
            float3 w = Wing(p.x);
            if (w.y == 0) return (float3)0;
            float D = Dip / 1.5, H = Size.y;
            float side = w.y > 0 ? 400 : 0;
            float tk = floor(Clock * 12.0);
            float k = Kick();
            float L = WingPx(w.y);
            float s = w.z / D;
            float y = p.y / D, Hd = H / D;

            // the sound: each stretch of the strip is a slice of the spectrum
            float u = saturate(w.z / L);
            float b = saturate(BandW(u) * 1.3);

            // the band's lower edge, lumpy and swelling with the music, and how far down the field below runs
            float bandB = Hd * .24 + (Noise(float2(s / 45.0 + side, Clock * .15)) - .5) * (7.0 + 7.0 * b + 4.0 * k);
            float below = Hd - bandB;

            // ---- the silhouettes: small forked gas flames, narrow at the band, asymmetrical, tails whipping ----
            float P = 112.0;
            float sw = s + 25.0 * Noise(float2(s / 200.0, side + 1.0));
            float ci = floor(sw / P);
            float sil = 0, fringe = 0, hot = 0;
            float fl = Clock * 11.0;                                      // the flicker: fast, like a gas flame in a draft
            [unroll] for (int n = -1; n <= 1; n++)
            {
                float cc = ci + n;
                float id = cc + side;
                if (Hash(float2(id, 1)) < .18) continue;

                float uc = saturate((cc * P) / max(L / D, 1.0));
                float e = saturate(BandW(uc) * 1.25 + .2 * (Bass + Mid));
                float draft = saturate(e * (.55 + .45 * Bass) + .4 * k);
                float grow = .55 + .45 * saturate(draft * 1.15 + .15 * Bass);

                float rise = Clock * 2.6 + id * 6.0;
                float sway = sin(Clock * .9 + id * 1.93);
                float drift = (Noise(float2(id * 2.7, Clock * .17)) - .5) * (3.0 + 14.0 * draft);
                float xc = (cc + .5 + (Hash(float2(id, 2)) - .5) * .35) * P + 6.0 * sway + drift;
                float wS = P * (.50 + .28 * Hash(float2(id, 3)));

                float t = saturate((y - bandB) / max(below, 1));
                float tl = (.45 + .30 * Hash(float2(id, 14))) * (.62 + .58 * grow);
                tl = min(tl * (1.0 + (Noise(float2(id * 4.3, fl * .6)) - .5) * (.12 + .3 * draft)), .98);   // the tip licks longer and shorter
                float tt = saturate(t / tl);
                float freedom = smoothstep(.08, .68, tt);
                float rootSmooth = smoothstep(.05, .32, tt);

                // the root holds at the band, the tail swings; a fast whip starts below the belly
                float snake = (Noise(float2(tt * 3.2 + rise * .55, id * 5.9)) - .5) * (6.0 + 22.0 * draft) * freedom;
                float lean = (y - bandB) * (Noise(float2(id * 9.7, Clock * .21)) - .5) * (.06 + .22 * draft) * tt;
                float rootOff = (Hash(float2(id, 37)) - .5) * .035 * wS * (1.0 - tt);
                float spine = xc + rootOff + snake + lean;

                // narrow at the band, belly low, then a long taper; the two flanks breathe apart
                float rootW = .09 + .015 * Hash(float2(id, 38));
                float swell = smoothstep(0.0, .34, tt);
                float wMain = wS * grow * (rootW + .27 * swell) * pow(1.0 - tt, .68);
                float billow = Noise(float2(tt * 3.2 + rise * 1.2, id * 7.3)) - .5;
                float ripple = sin(tt * 8.5 + rise * 1.8 + id * 3.86);
                float flick = Noise(float2(tt * 6.5 + rise * .9, id * 11.7 + 4.2)) - .5;
                // the tail whips fast below the belly, riding the flick that is already computed
                float whip = flick * wS * (.08 + .24 * draft) * smoothstep(.45, 1.0, tt);
                spine += whip;
                wMain *= 1 + (.26 + .36 * draft) * 2 * billow * rootSmooth + (.06 + .14 * draft) * freedom * ripple * rootSmooth + (.05 + .12 * draft) * freedom * 2 * flick * rootSmooth;
                wMain = max(wMain, .018 * wS);
                float asym = billow * (1.0 + .5 * draft) * rootSmooth;
                float sideBias = (Hash(float2(id, 30)) - .5) * .5 * rootSmooth;
                float wL = max(wMain * (1.0 + asym + sideBias), .015 * wS);
                float wR = max(wMain * (1.0 - asym * .7 - sideBias * .7), .015 * wS);

                float tipY = bandB + below * tl;
                float dMain = y < bandB ? 1000.0 : max(max((spine - wL) - sw, sw - (spine + wR)), (y - tipY) * 3.0);

                // a side lick on one flank
                float sSign = Hash(float2(id, 21)) < .5 ? -1.0 : 1.0;
                float sStart = .12 + .10 * Hash(float2(id, 22));
                float sLen = (.30 + .20 * Hash(float2(id, 23))) * (.75 + .25 * grow);
                float sT = saturate((t - sStart) / max(sLen, .05));
                float sW = wS * grow * (.10 + .035 * Hash(float2(id, 24))) * pow(1.0 - sT, .55) * smoothstep(0, .16, sT) * (1.0 - smoothstep(.60, .90, tt));
                float sOff = sSign * (wMain + sW * .60) * (.75 + .25 * draft);
                float dSide = (y < bandB || sW < .05) ? 1000.0 : abs(sw - (spine + sOff + whip * .4)) - sW;

                // a long forked tip on the other flank: it leaves the belly and passes the main tip
                float fSide = -sSign;
                float fStart = .48 + .06 * Hash(float2(id, 34));
                float fEnd = min(1.0, tl + .12 + .18 * Hash(float2(id, 39)));
                float fT = saturate((t - fStart) / max(fEnd - fStart, .05));
                float fW = wS * grow * (.070 + .030 * Hash(float2(id, 35)));
                float fOff = fSide * wS * (.09 + .06 * Hash(float2(id, 36))) * smoothstep(0.0, .22, fT);
                float fX = spine + fOff + whip * .6;
                float fWid = fW * pow(1.0 - fT, .60) * smoothstep(0.0, .15, fT);
                float dFork = (y < bandB || fWid < .06) ? 1000.0 : abs(sw - fX) - fWid;

                // the edges flutter: small ripples run down the flame from its root to its tip
                float flut = (Noise(float2(sw / 7.0 + id * 3.1, (y - bandB) / 9.0 - fl)) - .5) * (2.0 + 6.0 * draft) * freedom;
                dMain += flut; dSide += flut; dFork += flut;
                float d = min(dMain, min(dSide, dFork));
                // its root burns hot in the band
                hot = max(hot, exp(-pow((sw - (xc + rootOff)) / (wS * .14), 2)) * (.5 + .5 * Noise(float2(id * 2.1, fl * .8))) * (.25 + .75 * draft));
                float sh = smoothstep(4.5, -3.5, d);
                sil = max(sil, sh);

                fringe = max(fringe, exp(-pow((dMain - 1.5) / 2.0, 2)) * smoothstep(.05, .85, t) * smoothstep(.20, 1.0, wMain) * (1.0 - smoothstep(.78, .98, tt)));
                fringe = max(fringe, exp(-pow((dSide - 1.5) / 2.0, 2)) * smoothstep(.10, .90, t) * (0.35 + 0.65 * b));
            }

            // ---- the blue field: it rises from the foot as high as its band ----
            float lh = below * (.30 + .70 * b + .12 * k) * (.85 + .3 * Noise(float2(s / 70.0 + side, Clock * .2)));
            float top = Hd - lh;
            float lt = saturate((Hd - y) / max(lh, 1));               // 0 at the foot, 1 at the light's top
            // its top licks upward in tongues
            float lick = (Noise(float2(s / 16.0 + side, (y + Clock * 30.0) / 14.0)) - .5) * (5.0 + 13.0 * b);
            float lightM = smoothstep(top - 10.0 + lick, top + 14.0 + lick, y) * step(bandB - 6.0, y);
            float3 blue = lerp(float3(.03, .32, .7), float3(.03, .1, .75), smoothstep(.0, .55, lt));
            blue = lerp(blue, float3(.01, .02, .3), smoothstep(.55, 1.0, lt));
            float3 field = blue * lightM * (.05 + 1.0 * b + .35 * k) * (.8 + .3 * Noise(float2(s / 30.0, y / 12.0 + Clock * 2.2))) * (.9 + .2 * Noise(float2(s / 60.0 + side, Clock * 4.0)));
            // a deep blue wash under the band even where the light has not reached
            field += float3(.004, .004, .06) * smoothstep(Hd, bandB, y) * step(bandB - 4.0, y) * (.15 + Level);

            float3 c = field * (1 - sil) + float3(.15, 1.0, .8) * fringe * (1 - sil) * lightM * (.1 + .5 * b);

            // ---- the molten band: salmon-pink, hot beads, magenta along its lower edge ----
            float bt = saturate(y / max(bandB, 1));
            float inBand = smoothstep(bandB + 3.0, bandB - 3.0, y);
            float beads = .7 + .6 * pow(Noise(float2(s / 26.0 + side, Clock * .25)), 2.0);
            // measured on the take: salmon-red (linear 1 : .2 : .1), crimson toward the edge, dark magenta on it
            float3 bc = lerp(float3(1.0, .17, .09), float3(1.0, .34, .22), exp(-pow((bt - .4) / .3, 2)) * saturate(beads - .3));
            bc = lerp(bc, float3(.75, .02, .07), smoothstep(.62, .9, bt));
            bc = lerp(bc, float3(.3, .0, .1), smoothstep(.9, 1.05, bt));
            // dust and scratches on the band: dark specks and short bright hairs
            float2 g = floor(float2(s / 1.5, y / 1.5));
            float dark = step(.988, Hash(g + side));
            float hair = step(.992, Hash(floor(float2(s / 6.0, y / 1.2)) + tk)) * step(.5, Treble + k);
            float lvl = .1 + .7 * Level + .4 * k;
            c = lerp(c, bc * beads * lvl * (1 - .7 * dark) + float3(1, .85, .7) * hair * .5, inBand * (1 - sil));
            c += float3(1.0, .42, .06) * hot * exp(-pow((y - (bandB - 6.0)) / 7.0, 2)) * lvl * .55 * (1 - sil);
            return c;
        }
        """;
}
