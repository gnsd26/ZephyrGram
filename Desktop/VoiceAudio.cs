using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Concentus;
using Concentus.Enums;

namespace Zephyr;

static class VoiceAudio {
    public const int SampleRate = 16000;
    public const int PlaybackRate = 24000;
    const int OggRate = 48000;
    const int MaxPlaybackSamples = 30 * 60 * PlaybackRate;
    const int FrameSize = SampleRate / 50;
    const int WaveformCount = 100;
    static readonly byte[] Vendor = Encoding.UTF8.GetBytes("ZephyrGram");
    static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(index => {
        uint value = (uint)index << 24;
        for (int bit = 0; bit < 8; bit++)
            value = (value << 1) ^ ((value & 0x80000000) != 0 ? 0x04c11db7u : 0);
        return value;
    }).ToArray();

    public sealed record Note(byte[] Ogg, int Duration, string Waveform);
    public sealed record Preview(MemoryStream Wave, TimeSpan Duration);

    static VoiceAudio() => OpusCodecFactory.AttemptToUseNativeLibrary = false;

    public static Note Encode(short[] audio, CancellationToken token) {
        if (audio.Length == 0) throw new InvalidDataException("Запись пуста");
        using var encoder = OpusCodecFactory.CreateEncoder(SampleRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
        encoder.Bitrate = 24000;
        int lookahead = encoder.Lookahead;
        int preskip = lookahead * OggRate / SampleRate;
        var head = new byte[19];
        "OpusHead"u8.CopyTo(head);
        head[8] = 1;
        head[9] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(10), (ushort)preskip);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(12), SampleRate);
        var tags = new byte[16 + Vendor.Length];
        "OpusTags"u8.CopyTo(tags);
        BinaryPrimitives.WriteInt32LittleEndian(tags.AsSpan(8), Vendor.Length);
        Vendor.CopyTo(tags, 12);

        using var ogg = new MemoryStream();
        int serial = RandomNumberGenerator.GetInt32(int.MaxValue);
        int sequence = 0;
        WritePage(ogg, serial, sequence++, 2, 0, new[] { head });
        WritePage(ogg, serial, sequence++, 0, 0, new[] { tags });
        var packets = new List<byte[]>(25);
        var frame = new short[FrameSize];
        var buffer = new byte[1275];
        int paddedLength = audio.Length + lookahead;
        for (int offset = 0; offset < paddedLength; offset += FrameSize) {
            token.ThrowIfCancellationRequested();
            Array.Clear(frame);
            int count = Math.Min(FrameSize, audio.Length - offset);
            if (count > 0) audio.AsSpan(offset, count).CopyTo(frame);
            int encoded = encoder.Encode(frame, FrameSize, buffer, buffer.Length);
            packets.Add(buffer.AsSpan(0, encoded).ToArray());
            bool last = offset + FrameSize >= paddedLength;
            if (last || packets.Count == 25) {
                long granule = (long)Math.Min(offset + FrameSize, paddedLength) * OggRate / SampleRate;
                WritePage(ogg, serial, sequence++, last ? (byte)4 : (byte)0, granule, packets);
                packets.Clear();
            }
        }
        int duration = (audio.Length + SampleRate - 1) / SampleRate;
        return new Note(ogg.ToArray(), duration, Waveform(audio));
    }

    static string Waveform(short[] audio) {
        var peaks = new int[WaveformCount];
        int peakSum = 0;
        for (int bucket = 0; bucket < peaks.Length; bucket++) {
            int start = (int)((long)bucket * audio.Length / peaks.Length);
            int end = (int)((long)(bucket + 1) * audio.Length / peaks.Length);
            for (int i = start; i < end; i++)
                peaks[bucket] = Math.Max(peaks[bucket], Math.Abs((int)audio[i]));
            peakSum += peaks[bucket];
        }
        int normalization = Math.Max(750, 9 * peakSum / (5 * peaks.Length));
        var packed = new byte[(peaks.Length * 5 + 7) / 8];
        for (int i = 0; i < peaks.Length; i++) {
            int sample = Math.Min(31, peaks[i] * 31 / normalization);
            int offset = i * 5;
            packed[offset / 8] |= (byte)(sample << (offset % 8));
            if (offset % 8 > 3) packed[offset / 8 + 1] |= (byte)(sample >> (8 - offset % 8));
        }
        return Convert.ToBase64String(packed);
    }

    static uint Crc(ReadOnlySpan<byte> page) {
        uint crc = 0;
        foreach (byte value in page)
            crc = (crc << 8) ^ CrcTable[(byte)((crc >> 24) ^ value)];
        return crc;
    }

    static void WritePage(Stream stream, int serial, int sequence, byte flags, long granule, IReadOnlyList<byte[]> packets) {
        int segments = packets.Sum(packet => packet.Length / 255 + 1);
        var page = new byte[27 + segments + packets.Sum(packet => packet.Length)];
        "OggS"u8.CopyTo(page);
        page[5] = flags;
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), granule);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(14), serial);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(18), sequence);
        page[26] = (byte)segments;
        int segment = 27;
        int body = 27 + segments;
        foreach (byte[] packet in packets) {
            int fullSegments = packet.Length / 255;
            page.AsSpan(segment, fullSegments).Fill(255);
            segment += fullSegments;
            page[segment++] = (byte)(packet.Length % 255);
            packet.CopyTo(page, body);
            body += packet.Length;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(22), Crc(page));
        stream.Write(page);
    }

    public static Preview Decode(Stream input, CancellationToken token) {
        using var decoder = OpusCodecFactory.CreateDecoder(PlaybackRate, 1);
        using var packet = new MemoryStream();
        using var wave = new MemoryStream();
        wave.SetLength(44);
        wave.Position = 44;
        var page = new byte[27 + 255 + 255 * 255];
        var pcm = new short[PlaybackRate * 120 / 1000];
        int serial = 0, sequence = 0, headers = 0, remainingSkip = 0, preskip = 0;
        double gain = 1;
        int next;
        while ((next = input.ReadByte()) != -1) {
            token.ThrowIfCancellationRequested();
            page[0] = (byte)next;
            input.ReadExactly(page.AsSpan(1, 26));
            if (!page.AsSpan(0, 4).SequenceEqual("OggS"u8) || page[4] != 0)
                throw new InvalidDataException("Некорректная страница Ogg");
            int flags = page[5];
            int pageSerial = BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(14));
            int pageSequence = BinaryPrimitives.ReadInt32LittleEndian(page.AsSpan(18));
            if (sequence == 0) serial = pageSerial;
            if (pageSerial != serial || pageSequence != sequence++ || ((flags & 1) != 0) != (packet.Length != 0))
                throw new InvalidDataException("Нарушена последовательность страниц Ogg");
            int segments = page[26], bodyOffset = 27 + segments, pageLength = bodyOffset;
            input.ReadExactly(page.AsSpan(27, segments));
            for (int i = 27; i < bodyOffset; i++) pageLength += page[i];
            input.ReadExactly(page.AsSpan(bodyOffset, pageLength - bodyOffset));
            uint checksum = BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(22));
            page.AsSpan(22, 4).Clear();
            if (Crc(page.AsSpan(0, pageLength)) != checksum)
                throw new InvalidDataException("Повреждена контрольная сумма Ogg");
            for (int i = 27; i < 27 + segments; i++) {
                int length = page[i];
                packet.Write(page, bodyOffset, length);
                bodyOffset += length;
                if (packet.Length > (headers < 2 ? 1048576 : 61440))
                    throw new InvalidDataException("Слишком большой пакет Opus");
                if (length == 255) continue;
                var data = packet.GetBuffer().AsSpan(0, (int)packet.Length);
                if (headers == 0) {
                    if (data.Length < 19 || !data[..8].SequenceEqual("OpusHead"u8) || data[9] != 1 || data[18] != 0)
                        throw new InvalidDataException("Требуется одноканальная запись Opus");
                    preskip = BinaryPrimitives.ReadUInt16LittleEndian(data[10..]);
                    remainingSkip = preskip / (OggRate / PlaybackRate);
                    gain = Math.Pow(10, BinaryPrimitives.ReadInt16LittleEndian(data[16..]) / (20.0 * 256));
                    headers++;
                } else if (headers == 1) {
                    if (!data.StartsWith("OpusTags"u8)) throw new InvalidDataException("Не найдены метаданные Opus");
                    headers++;
                } else {
                    if (data.Length == 0) throw new InvalidDataException("Пустой пакет Opus");
                    int count = decoder.Decode(data, pcm, pcm.Length, false);
                    int skip = Math.Min(remainingSkip, count);
                    remainingSkip -= skip;
                    if (gain != 1)
                        for (int sample = skip; sample < count; sample++)
                            pcm[sample] = (short)Math.Clamp(Math.Round(pcm[sample] * gain), short.MinValue, short.MaxValue);
                    int samplesToWrite = count - skip;
                    if ((wave.Length - 44) / sizeof(short) + samplesToWrite > MaxPlaybackSamples + pcm.Length)
                        throw new InvalidDataException("Запись превышает предел воспроизведения в 30 минут");
                    wave.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan(skip, samplesToWrite)));
                }
                packet.SetLength(0);
            }
            if ((flags & 4) == 0) continue;
            long granule = BinaryPrimitives.ReadInt64LittleEndian(page.AsSpan(6));
            long samples = (granule - preskip) / (OggRate / PlaybackRate);
            if (samples > MaxPlaybackSamples)
                throw new InvalidDataException("Запись превышает предел воспроизведения в 30 минут");
            if (headers != 2 || packet.Length != 0 || samples <= 0 || samples > (wave.Length - 44) / 2)
                throw new InvalidDataException("Некорректная длительность записи Opus");
            int audioBytes = checked((int)(samples * 2));
            var result = new MemoryStream(wave.GetBuffer());
            result.SetLength(44 + audioBytes);
            WriteWaveHeader(result, PlaybackRate, audioBytes);
            return new Preview(result, TimeSpan.FromSeconds((double)(granule - preskip) / OggRate));
        }
        throw new EndOfStreamException("Запись Opus обрывается");
    }

    public static MemoryStream MakeWave(short[] audio) {
        var wave = new MemoryStream(44 + audio.Length * 2);
        WriteWaveHeader(wave, SampleRate, audio.Length * 2);
        wave.Position = 44;
        wave.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(audio.AsSpan()));
        wave.Position = 0;
        return wave;
    }

    static void WriteWaveHeader(Stream wave, int rate, int bytes) {
        Span<byte> header = stackalloc byte[44];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], 36 + bytes);
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], rate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], rate * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header[32..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header[34..], 16);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..], bytes);
        wave.Position = 0;
        wave.Write(header);
        wave.Position = 0;
    }
}
