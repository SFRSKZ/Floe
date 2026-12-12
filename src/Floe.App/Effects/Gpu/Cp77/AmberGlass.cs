namespace Floe.App.Effects.Gpu.Cp77;

/// <summary>
/// The parts both amber-screen scenes share: the light streaks deep in the screen, and the reeded glass in front of
/// it. A scene's cbuffer must carry Size, Dip, Fade, Clock, Bend, Glint, Gold, Ember and Deep under those names, and
/// its field pass must draw the screen into the feedback texture the show pass reads as Last.
/// </summary>
internal static class AmberGlass
{
    public const string Aces = """

        float3 Aces(float3 x)
        {
            return saturate((x * ((2.51 * x) + 0.03)) / ((x * ((2.43 * x) + 0.59)) + 0.14));
        }

        """;

    public const string Streaks = """

        float3 Streaks(float2 p)
        {
            // light streaks deep in the screen: wavy, smeared sideways, each with a hot thread in its middle
            float y = p.y / Size.y;
            float3 c = Deep.rgb * 0.05;
            [unroll]
            for (int i = 0; i < 5; i++)
            {
                float fi = i;
                float centre = 0.5 + (0.34 * sin((p.x * 0.0017 * (1 + (fi * 0.41))) + (Clock * (0.22 + (0.07 * fi))) + (fi * 1.7)));
                centre += 0.05 * sin((p.x * 0.011) + (fi * 3.1) - (Clock * 0.6));
                float w = 0.03 + (0.022 * fi);
                float k = (y - centre) / w;
                // the streaks swell and thin along their length like long exposures
                float along = 0.55 + (0.45 * sin((p.x * 0.0031) + (fi * 2.3) - (Clock * 0.35)));
                float3 tint = lerp(lerp(Gold.rgb, Ember.rgb, 0.6), Deep.rgb, saturate(fi * 0.3));
                c += tint * along * ((exp(-k * k) * (0.2 - (0.028 * fi))) + (exp(-k * k * 16) * (0.22 - (0.04 * fi))));
            }
            return c;
        }
        """;

    // the glass: slanted reeded ribs, each a small cylinder lens over the screen
    public const string Show = """

        float3 Screen(float2 p)
        {
            return Last.SampleLevel(Linear, p / Size, 0).rgb;
        }

        float4 main(float4 position : SV_Position) : SV_Target
        {
            float2 p = position.xy;
            float pitch = 4.0 * Dip;
            float2 n = float2(0.866, 0.5);                  // across the ribs
            float2 t = float2(0.5, -0.866);                 // along them: they lean right going up
            float u = dot(p, n) / pitch;
            float rib = floor(u);
            float f = frac(u) - 0.5;                        // -0.5..0.5 across one rib

            // each rib shifts what is behind it; the bass bends the glass harder, and the bend wanders along the strip
            float swim = 0.8 + (0.25 * sin((rib * 0.37) + (Clock * 0.8))) + (0.2 * sin((p.x * 0.004) - (Clock * 0.5)));
            float k = -(0.9 + (1.5 * Bend)) * swim;
            float2 off = n * (f * pitch * k);

            // a few taps along the rib: reeded glass scatters along its length, so the screen glows inside each rib
            float3 c = 0;
            [unroll]
            for (int i = -2; i <= 2; i++)
            {
                float2 q = p + off + (t * (i * 0.55 * Dip));
                c.r += Screen(q + (n * (f * pitch * 0.18))).r;
                c.g += Screen(q).g;
                c.b += Screen(q - (n * (f * pitch * 0.18))).b;
            }
            c /= 5;

            // the groove between ribs is dark, the near side of each rib carries a thin highlight of the light behind
            float groove = smoothstep(0.36, 0.5, abs(f));
            c *= 1 - (0.7 * groove);
            float lum = dot(c, float3(0.3, 0.55, 0.15));
            float hk = (f + 0.28) / 0.07;
            float glint = Glint * step(0.8, Hash(float2(rib, floor(Clock * 6)))) * saturate(lum * 3);
            c += float3(1, 0.78, 0.42) * exp(-hk * hk) * ((0.025 + (0.6 * lum)) + (1.1 * glint));

            // the screen is tiled from LED panels: each a hair brighter or darker, a dark seam between them
            float panelW = 210 * Dip;
            float panel = floor(p.x / panelW);
            c *= 0.9 + (0.2 * Hash(float2(panel, 7.3)));
            float seam = abs(frac(p.x / panelW) - 0.5) * panelW;
            c *= 1 - (0.75 * saturate((0.5 * Dip) + 0.5 - abs(seam - (0.5 * panelW))));

            float3 colour = pow(Aces(c * 0.95), 1 / 2.2);
            // a screen panel, the top rows fading out so the strip has no hard upper edge
            float alpha = 0.93 * smoothstep(0, 0.14 * Size.y, p.y);
            alpha = max(alpha, max(colour.r, max(colour.g, colour.b)));
            return float4(colour * alpha * Fade, alpha * Fade);
        }
        """;
}
