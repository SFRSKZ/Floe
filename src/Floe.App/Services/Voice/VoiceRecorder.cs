using System.Runtime.InteropServices;

namespace Floe.App.Services.Voice;

/// <summary>
/// Records Windows' default microphone as Whisper wants it (16 kHz, mono) until <see cref="SpeechGate"/> hears the end of
/// the command or <see cref="Stop"/> is called. The microphone is open only for that long.
/// </summary>
public sealed class VoiceRecorder
{
    public const int Rate = 16000;
    private const int Chunk = (int)(Rate * SpeechGate.ChunkSeconds), Buffers = 8;
    private volatile bool _stop;

    public void Stop() => _stop = true;

    /// <summary>The recording, or null when nobody spoke. Throws when the microphone cannot be opened.</summary>
    public Task<float[]?> RecordAsync() => Task.Factory.StartNew(Record, TaskCreationOptions.LongRunning);

    private float[]? Record()
    {
        var format = new WaveFormat { Tag = 1, Channels = 1, Rate = Rate, BytesPerSecond = Rate * 2, BlockAlign = 2, Bits = 16 };
        using var ready = new AutoResetEvent(false);
        const int callbackEvent = 0x50000;
        int error = waveInOpen(out var device, -1, ref format, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, callbackEvent);
        if (error != 0) throw new InvalidOperationException($"waveInOpen {error}");

        int headerSize = Marshal.SizeOf<WaveHeader>();
        var headers = new IntPtr[Buffers];
        var data = new IntPtr[Buffers];
        var sound = new List<float>(Rate * 6);
        var gate = new SpeechGate();
        try
        {
            for (int i = 0; i < Buffers; i++)
            {
                data[i] = Marshal.AllocHGlobal(Chunk * 2);
                headers[i] = Marshal.AllocHGlobal(headerSize);
                Marshal.StructureToPtr(new WaveHeader { Data = data[i], Length = Chunk * 2 }, headers[i], false);
                Check(waveInPrepareHeader(device, headers[i], headerSize));
                Check(waveInAddBuffer(device, headers[i], headerSize));
            }

            Check(waveInStart(device));
            var samples = new short[Chunk];
            for (int next = 0; !_stop;)
            {
                // a microphone pulled out mid-sentence stops filling buffers
                if (!ready.WaitOne(2000)) throw new InvalidOperationException("the microphone went silent");
                while (!_stop)
                {
                    var header = Marshal.PtrToStructure<WaveHeader>(headers[next]);
                    if ((header.Flags & 1) == 0) break; // WHDR_DONE
                    int count = header.Recorded / 2;
                    Marshal.Copy(header.Data, samples, 0, count);
                    double sum = 0;
                    for (int k = 0; k < count; k++)
                    {
                        float value = samples[k] / 32768f;
                        sound.Add(value);
                        sum += value * value;
                    }

                    Check(waveInAddBuffer(device, headers[next], headerSize));
                    next = (next + 1) % Buffers;
                    if (count > 0 && gate.Add(Math.Sqrt(sum / count))) return gate.Heard ? sound.ToArray() : null;
                }
            }

            gate.Finish();
            return gate.Heard ? sound.ToArray() : null;
        }
        finally
        {
            waveInReset(device);
            for (int i = 0; i < Buffers; i++)
            {
                if (headers[i] != IntPtr.Zero)
                {
                    waveInUnprepareHeader(device, headers[i], headerSize);
                    Marshal.FreeHGlobal(headers[i]);
                }

                if (data[i] != IntPtr.Zero) Marshal.FreeHGlobal(data[i]);
            }

            waveInClose(device);
        }
    }

    private static void Check(int error)
    {
        if (error != 0) throw new InvalidOperationException($"waveIn {error}");
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public short Tag, Channels;
        public int Rate, BytesPerSecond;
        public short BlockAlign, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public int Length, Recorded;
        public IntPtr User;
        public int Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveInOpen(out IntPtr device, int id, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);

    [DllImport("winmm.dll")]
    private static extern int waveInPrepareHeader(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveInUnprepareHeader(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveInAddBuffer(IntPtr device, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveInStart(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveInReset(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveInClose(IntPtr device);
}
