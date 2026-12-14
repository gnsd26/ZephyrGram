using System.Runtime.InteropServices;
using System.Text;

namespace Zephyr;

sealed class VoiceCapture : IDisposable {
    public const int Limit = 10 * 60 * VoiceAudio.SampleRate;
    const int BufferSamples = VoiceAudio.SampleRate / 20;
    const int BufferSize = BufferSamples * sizeof(short);
    const int BufferCount = 24;
    const int WaveHeaderDone = 1;
    static readonly uint HeaderSize = (uint)Marshal.SizeOf<WaveHeader>();
    readonly Queue<BufferSlot> available = new();
    readonly List<BufferSlot> buffers = new();
    readonly MemoryStream audio = new();
    readonly short[] copy = new short[BufferSamples];
    IntPtr input;

    public int Samples => (int)(audio.Length / sizeof(short));
    public int Level { get; private set; }

    public VoiceCapture() {
        var format = new WaveFormat {
            FormatTag = 1,
            Channels = 1,
            SamplesPerSecond = VoiceAudio.SampleRate,
            BytesPerSecond = VoiceAudio.SampleRate * sizeof(short),
            BlockAlign = sizeof(short),
            BitsPerSample = 16
        };
        try {
            Check(waveInOpen(out input, uint.MaxValue, ref format, IntPtr.Zero, UIntPtr.Zero, 0));
            for (int i = 0; i < BufferCount; i++) {
                var slot = new BufferSlot();
                buffers.Add(slot);
                slot.Data = Marshal.AllocHGlobal(BufferSize);
                slot.Header = Marshal.AllocHGlobal((int)HeaderSize);
                Marshal.StructureToPtr(new WaveHeader { Data = slot.Data, Length = BufferSize }, slot.Header, false);
                Check(waveInPrepareHeader(input, slot.Header, HeaderSize));
                slot.Prepared = true;
                Queue(slot);
            }
            Check(waveInStart(input));
        } catch {
            Dispose();
            throw;
        }
    }

    public void Poll() => ReadBuffers(true);

    public short[] Finish() {
        Check(waveInReset(input));
        ReadBuffers(false);
        var result = new short[Samples];
        Buffer.BlockCopy(audio.GetBuffer(), 0, result, 0, (int)audio.Length);
        return result;
    }

    void ReadBuffers(bool requeue) {
        Level = Level * 3 / 4;
        int remaining = available.Count;
        while (remaining-- > 0) {
            var slot = available.Peek();
            var header = Marshal.PtrToStructure<WaveHeader>(slot.Header);
            if ((header.Flags & WaveHeaderDone) == 0) break;
            available.Dequeue();
            int count = Math.Min(Limit - Samples, (int)Math.Min(header.Recorded, BufferSize) / sizeof(short));
            if (count > 0) {
                Marshal.Copy(slot.Data, copy, 0, count);
                for (int i = 0; i < count; i++) Level = Math.Max(Level, Math.Abs((int)copy[i]));
                audio.Write(MemoryMarshal.AsBytes(copy.AsSpan(0, count)));
            }
            if (requeue && Samples < Limit) Queue(slot);
        }
    }

    void Queue(BufferSlot slot) {
        Check(waveInAddBuffer(input, slot.Header, HeaderSize));
        available.Enqueue(slot);
    }

    public void Dispose() {
        if (input != IntPtr.Zero) {
            waveInReset(input);
            foreach (var slot in buffers)
                if (slot.Prepared)
                    slot.Prepared = waveInUnprepareHeader(input, slot.Header, HeaderSize) != 0;
            if (waveInClose(input) == 0) {
                input = IntPtr.Zero;
                foreach (var slot in buffers) slot.Prepared = false;
            }
        }
        foreach (var slot in buffers.Where(slot => !slot.Prepared)) {
            Marshal.FreeHGlobal(slot.Header);
            Marshal.FreeHGlobal(slot.Data);
        }
        buffers.RemoveAll(slot => !slot.Prepared);
        available.Clear();
        audio.Dispose();
    }

    static void Check(uint result) {
        if (result == 0) return;
        var error = new StringBuilder(256);
        waveInGetErrorText(result, error, 256);
        string detail = error.Length > 0 ? error.ToString() : result.ToString();
        throw new IOException("Не удалось использовать микрофон. " + detail);
    }

    sealed class BufferSlot {
        public IntPtr Header, Data;
        public bool Prepared;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormat {
        public ushort FormatTag, Channels;
        public uint SamplesPerSecond, BytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHeader {
        public IntPtr Data;
        public uint Length, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }

    [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr device, uint deviceId, ref WaveFormat format, IntPtr callback, UIntPtr instance, uint flags);
    [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr device);
    [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr device);
    [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr device);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint waveInGetErrorText(uint result, StringBuilder text, uint capacity);
}
