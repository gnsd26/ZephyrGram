namespace Zephyr;

public partial class Main {
    async Task VoiceTest(string root) {
        RecordVoice(null,null);
        if(RecordingVoice)throw new InvalidDataException("Voice window cleanup");
        await Task.Run(() => {
            static void Check(bool condition, string name) {
                if (!condition) throw new InvalidDataException(name);
            }
            int count = VoiceAudio.SampleRate + 717;
            var wave = new short[count];
            for (int i = count / 4; i < count; i++)
                wave[i] = (short)(8000 * Math.Sin(2 * Math.PI * 330 * i / VoiceAudio.SampleRate));
            var note = VoiceAudio.Encode(wave, default);
            string path = Path.Combine(root, "voice-test.ogg");
            try {
                File.WriteAllBytes(path, note.Ogg);
                using var ogg = File.OpenRead(path);
                var decoded = VoiceAudio.Decode(ogg, default);
                using var audio = decoded.Wave;
                Check(note.Duration == 2 && Math.Abs(decoded.Duration.TotalSeconds - (double)count / VoiceAudio.SampleRate) < 0.000001,
                    "Voice Opus duration");
                var bytes = audio.ToArray();
                Check(bytes.Length == 44 + count * VoiceAudio.PlaybackRate / VoiceAudio.SampleRate * sizeof(short) &&
                    bytes.AsSpan(44 + count * 2).ContainsAnyExcept((byte)0), "Voice Opus PCM");
                var content = VoiceContent(new string('f', 32), note);
                var voice = content["voice_note"];
                var waveform = Convert.FromBase64String(voice.S("waveform"));
                Check(content.Kind() == "inputMessageVoiceNote" && voice.Kind() == "inputVoiceNote" &&
                    voice["voice_note"].Kind() == "inputFileGenerated" &&
                    voice["voice_note"].N("expected_size") == note.Ogg.Length && voice.N("duration") == 2 &&
                    waveform.Length == 63 && waveform.AsSpan(0, 10).IndexOfAnyExcept((byte)0) == -1 &&
                    waveform.AsSpan(30, 30).IndexOfAnyExcept((byte)0) != -1, "TDLib voice note payload and waveform");
            } finally { File.Delete(path); }
        });
    }
}
