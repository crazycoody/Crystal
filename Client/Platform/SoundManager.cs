using System.Runtime.InteropServices;
using System.Text;

namespace Client.MirSounds;

// Sound IDs, delays and levels remain the ones defined by Crystal. Only local files are played.
internal static class SoundManager
{
    static readonly List<(int Id, Voice Voice, bool Loop)> voices = new();
    static readonly PriorityQueue<(int Id, bool Loop), long> pending = new();
    static int effectsVolume = 100, musicVolume = 100;
    public static Voice Music { get; private set; }
    public static int Vol
    {
        get => effectsVolume;
        set { effectsVolume = value; foreach (var v in voices) v.Voice.Volume(value); }
    }
    public static int MusicVol
    {
        get => musicVolume;
        set { musicVolume = value; Music?.Volume(value); }
    }
    public static void Create() => SoundList.LoadSoundList();
    static Voice Open(int index, bool loop, int volume)
    {
        if (!SoundList.Indexes.TryGetValue(index, out var name))
            name = index > 20000 ? $"M{(index-20000)/10}-{index%10}" : $"{index/10:000}-{index%10}";
        string root = Path.GetFullPath(Settings.SoundPath);
        var path = Path.GetFullPath(Path.Combine(root, name.Replace('\\','/')));
        if (!path.StartsWith(root, StringComparison.Ordinal)) return null;
        if (string.IsNullOrEmpty(Path.GetExtension(path))) path += File.Exists(path + ".wav") ? ".wav" : ".mp3";
        if (!File.Exists(path)) return null;
        if (OperatingSystem.IsMacOS()) return new AppleVoice(path, loop, volume);
        if (OperatingSystem.IsWindows()) return new WindowsVoice(path, loop, volume);
        return null;
    }
    public static void PlaySound(int index, bool loop = false, int delay = 0)
    {
        if (delay > 0) { pending.Enqueue((index,loop), CMain.Time + delay); return; }
        if (voices.Count(v => v.Id == index) >= (loop ? 1 : Math.Max(1, Settings.SoundOverLap))) return;
        if (Open(index, loop, Vol) is { } voice) voices.Add((index, voice, loop));
    }
    public static void StopSound(int index) => voices.RemoveAll(v =>
    {
        if (v.Id != index) return false;
        v.Voice.Dispose();
        return true;
    });
    public static void PlayMusic(int index, bool loop = false)
    {
        StopMusic();
        Music = Open(index, loop, MusicVol);
    }
    public static void StopMusic() { Music?.Dispose(); Music = null; }
    public static void ProcessDelayedSounds()
    {
        voices.RemoveAll(v =>
        {
            if (v.Voice.Playing) return false;
            v.Voice.Dispose();
            return true;
        });
        while (pending.TryPeek(out _, out var time) && time <= CMain.Time)
        {
            var v = pending.Dequeue();
            PlaySound(v.Id, v.Loop);
        }
    }
    public static void Dispose()
    {
        StopMusic();
        foreach (var v in voices) v.Voice.Dispose();
        voices.Clear();
        pending.Clear();
    }

    internal abstract class Voice : IDisposable
    {
        public abstract bool Playing { get; }
        public abstract void Volume(int volume);
        public abstract void Dispose();
    }

    sealed class AppleVoice : Voice
    {
        const string ObjC = "/usr/lib/libobjc.A.dylib";
        [DllImport(ObjC)] static extern nint objc_getClass(string name);
        [DllImport(ObjC)] static extern nint sel_registerName(string name);
        [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint Send(nint obj, nint sel);
        [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint Arg(nint obj, nint sel, nint arg);
        [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern nint Init(nint obj, nint sel, nint url, nint error);
        [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern void Level(nint obj, nint sel, float volume);
        [DllImport(ObjC, EntryPoint="objc_msgSend")] static extern byte Bool(nint obj, nint sel);
        static AppleVoice() => NativeLibrary.Load("/System/Library/Frameworks/AVFoundation.framework/AVFoundation");
        nint player;
        public AppleVoice(string path, bool loop, int volume)
        {
            nint utf8 = Marshal.StringToCoTaskMemUTF8(path);
            try
            {
                var str = Arg(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), utf8);
                var url = Arg(objc_getClass("NSURL"), sel_registerName("fileURLWithPath:"), str);
                var obj = Send(objc_getClass("AVAudioPlayer"), sel_registerName("alloc"));
                player = Init(obj, sel_registerName("initWithContentsOfURL:error:"), url, 0);
                if (loop) Arg(player, sel_registerName("setNumberOfLoops:"), -1);
                Volume(volume);
                Bool(player, sel_registerName("play"));
            }
            finally { Marshal.FreeCoTaskMem(utf8); }
        }
        public override bool Playing => Bool(player, sel_registerName("isPlaying")) != 0;
        public override void Volume(int volume) => Level(player, sel_registerName("setVolume:"), volume / 100f);
        public override void Dispose()
        {
            Send(player, sel_registerName("stop"));
            Send(player, sel_registerName("release"));
            player = 0;
        }
    }

    sealed class WindowsVoice : Voice
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string cmd, StringBuilder output, int size, nint hwnd);
        readonly string id = "crystal" + Guid.NewGuid().ToString("N");
        static void Command(string cmd) => mciSendString(cmd, null, 0, 0);
        public WindowsVoice(string path, bool loop, int volume)
        {
            Command($"open \"{path}\" type mpegvideo alias {id}");
            Volume(volume);
            Command($"play {id}" + (loop ? " repeat" : ""));
        }
        public override bool Playing
        {
            get
            {
                var mode = new StringBuilder(32);
                return mciSendString($"status {id} mode", mode, mode.Capacity, 0) == 0 && mode.ToString() == "playing";
            }
        }
        public override void Volume(int volume) => Command($"setaudio {id} volume to {volume * 10}");
        public override void Dispose() => Command($"close {id}");
    }
}
