using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Reflection;
internal static class Cable
{
    public static bool IsCable(Device device)
    {
        return device.Name.EndsWith(" (VB-Audio Virtual Cable)", StringComparison.OrdinalIgnoreCase)
            || device.Name.EndsWith(" (MicndVol)", StringComparison.OrdinalIgnoreCase);
    }

    public static Device Find(Audio audio,Flow flow)
    {
        foreach(Device device in audio.Devices(flow))
            if (IsCable(device) && device.Name.IndexOf("16 Ch", StringComparison.OrdinalIgnoreCase) < 0) return device;
        return null;
    }
    private static void ConfigureMicrophone(Audio audio, Device microphone)
    {
        string label = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru"
            ? "Микрофон" : "Microphone";
        string expected = label + " (MicndVol)";
        // Only migrate factory labels and labels created by our previous installer.
        string[] known = { "CABLE Output (VB-Audio Virtual Cable)", "MicndVol (VB-Audio Virtual Cable)",
                           "CABLE Output (MicndVol)", "MicndVol (MicndVol)" };
        if (!Array.Exists(known, name => string.Equals(name, microphone.Name, StringComparison.OrdinalIgnoreCase)))
            return;

        audio.RenameMicrophone(microphone.Id, label);
        for (int attempt = 0; attempt < 20; attempt++)
        {
            Device current = Find(audio, Flow.Capture);
            if (current != null && current.Id == microphone.Id &&
                current.Name == expected) return;
            System.Threading.Thread.Sleep(100);
        }
        throw new InvalidOperationException("Windows не подтвердила смену имени микрофона VB-CABLE.");
    }

    private static readonly Flow[] Flows = { Flow.Render, Flow.Capture };

    private static void RestoreDefaults(Audio audio, string[,] previous)
    {
        foreach (Flow flow in Flows)
        {
            var devices = audio.Devices(flow);
            for (int role = 0; role < 3; role++)
            {
                string original = previous[(int)flow, role];
                string current = audio.DefaultId(flow, role);
                if (original == null || original == current) continue;
                if (devices.Exists(d => d.Id == current && IsCable(d)) &&
                    devices.Exists(d => d.Id == original && !IsCable(d)))
                    audio.SetDefault(original, role);
            }
        }
    }

    public static void Install()
    {
        var previous = new string[2, 3];
        using (var audio = new Audio())
        {
            foreach (Flow flow in Flows)
                for (int role = 0; role < 3; role++)
                    previous[(int)flow, role] = audio.DefaultId(flow, role);
            Device microphone = Find(audio, Flow.Capture);
            if (microphone != null && Find(audio, Flow.Render) != null)
            {
                ConfigureMicrophone(audio, microphone);
                return;
            }
        }
        string dir=Path.Combine(Path.GetTempPath(),"MicndVol-"+Guid.NewGuid().ToString("N"));
        using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("Cable.zip"))
        using(var zip=new ZipArchive(data)) zip.ExtractToDirectory(dir);
        try {
            var start=new ProcessStartInfo(Path.Combine(dir,"VBCABLE_Setup_x64.exe"),"-i -h");
            start.WorkingDirectory=dir;
            start.Verb="runas";
            using (var audio = new Audio())
            using (var installer = Process.Start(start))
            {
                // Windows publishes the endpoints and changes roles asynchronously.
                while (!installer.WaitForExit(200)) RestoreDefaults(audio, previous);
                int stable = 0;
                for (int i = 0; i < 75 && stable < 15; i++)
                {
                    RestoreDefaults(audio, previous);
                    bool ready = Find(audio, Flow.Render) != null && Find(audio, Flow.Capture) != null;
                    stable = ready ? stable + 1 : 0;
                    System.Threading.Thread.Sleep(200);
                }
                RestoreDefaults(audio, previous);
                Device microphone = Find(audio, Flow.Capture);
                if (microphone == null) throw new InvalidOperationException("VB-CABLE: перезагрузите Windows и проверьте установку.");
                ConfigureMicrophone(audio, microphone);
            }
        } finally { try { Directory.Delete(dir,true); } catch(IOException) {} }
    }
}
