using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Floe.App.Services.Voice;

/// <summary>Reads recorded commands from files, for trying the model and the grammar without a microphone; changes nothing.</summary>
internal static class VoiceProbe
{
    public static string Run(string folder)
    {
        VoiceSettings.Load();
        GlassSettings.Load();
        var model = Environment.GetEnvironmentVariable("FLOE_VOICE_MODEL") ?? VoiceSettings.Current.ModelPath;
        var settings = VoiceCatalog.Build();
        var report = new StringBuilder();
        using var reader = new VoiceReader();
        var clock = Stopwatch.StartNew();
        reader.WarmAsync(model).GetAwaiter().GetResult();
        report.AppendLine($"model {clock.ElapsedMilliseconds}ms");
        foreach (var path in Directory.GetFiles(folder, "*.wav").Order())
        {
            var bytes = File.ReadAllBytes(path);
            int at = bytes.AsSpan().IndexOf("data"u8) + 8;
            var sound = MemoryMarshal.Cast<byte, short>(bytes.AsSpan(at, (bytes.Length - at) / 2 * 2)).ToArray().Select(s => s / 32768f).ToArray();
            clock.Restart();
            var text = reader.ReadAsync(model, sound).GetAwaiter().GetResult();
            var took = clock.ElapsedMilliseconds;
            var match = VoiceGrammar.Find(text, settings);
            var result = match is null ? "-" : match.Apply is null ? $"? {match.Text}" : match.Text.Length > 0 ? match.Text : match.Setting!.Label;
            report.AppendLine($"{Path.GetFileNameWithoutExtension(path)} | {took}ms | {text} | {result}");
        }

        return report.ToString();
    }
}
