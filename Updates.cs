using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class UpdateService : IDisposable
{
    internal const string Repository = "Glouziz/MicndVol";
    private readonly HttpClient client;
    private readonly ToolStripMenuItem menu;
    private bool busy;
    private bool disposed;

    public UpdateService(ToolStripMenuItem menu)
    {
        this.menu = menu;
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MicndVol/" + CurrentVersion);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    private static Version CurrentVersion
    {
        get { return Assembly.GetExecutingAssembly().GetName().Version; }
    }

    public async void Check(bool manual)
    {
        if (busy || disposed) return;
        busy = true;
        menu.Enabled = false;
        menu.Text = Ui.Text("Проверка обновлений…", "Checking for updates…");
        try
        {
            Release release;
            using (var response = await client.GetAsync("https://api.github.com/repos/" + Repository + "/releases/latest"))
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    if (manual) MessageBox.Show(Ui.Text("Опубликованных обновлений пока нет.", "No updates have been published yet."), "MicndVol");
                    return;
                }
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync();
                release = new JavaScriptSerializer().Deserialize<Release>(json);
            }
            if (disposed) return;
            Version latest;
            if (release == null || release.draft || release.prerelease ||
                !Version.TryParse((release.tag_name ?? "").TrimStart('v'), out latest))
                throw new InvalidDataException(Ui.Text("Сервер вернул некорректную версию.", "The server returned an invalid version."));
            // Build and revision may be omitted in a release tag.
            latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build), Math.Max(0, latest.Revision));
            if (latest <= CurrentVersion)
            {
                if (manual) MessageBox.Show(Ui.Text("Установлена последняя версия ", "You have the latest version, ") + CurrentVersion.ToString(3) + ".", "MicndVol");
                return;
            }
            Asset executable = FindAsset(release, "MicndVol.exe");
            Asset checksum = FindAsset(release, "MicndVol.exe.sha256");
            ValidateAsset(executable, release.tag_name);
            ValidateAsset(checksum, release.tag_name);
            if (MessageBox.Show(Ui.Text("Доступна версия ", "Version available: ") + latest.ToString(3) +
                Ui.Text(".\n\nСкачать и установить обновление? MicndVol перезапустится, настройки сохранятся.", ".\n\nDownload and install the update? MicndVol will restart and keep your settings."),
                Ui.Text("Обновление MicndVol", "MicndVol update"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;

            menu.Text = Ui.Text("Загрузка обновления…", "Downloading update…");
            string folder = Path.Combine(Path.GetTempPath(), "MicndVol-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            bool launched = false;
            try
            {
                string hashText = (await client.GetStringAsync(checksum.browser_download_url)).Trim();
                string expected = hashText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
                if (!IsHash(expected)) throw new InvalidDataException(Ui.Text("Некорректная контрольная сумма.", "Invalid checksum."));
                string staged = Path.Combine(folder, "MicndVol.new.exe");
                using (var response = await client.GetAsync(executable.browser_download_url, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    using (var input = await response.Content.ReadAsStreamAsync())
                    using (var output = File.Create(staged))
                    {
                        byte[] buffer = new byte[81920];
                        long total = 0;
                        int count;
                        while ((count = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                        {
                            total += count;
                            if (total > 32 * 1024 * 1024) throw new InvalidDataException(Ui.Text("Файл обновления слишком большой.", "The update file is too large."));
                            await output.WriteAsync(buffer, 0, count);
                        }
                    }
                }
                if (!String.Equals(Hash(staged), expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Ui.Text("Контрольная сумма обновления не совпала.", "The update checksum did not match."));
                if (AssemblyName.GetAssemblyName(staged).Version != latest)
                    throw new InvalidDataException(Ui.Text("Версия файла не совпала с релизом.", "The file version did not match the release."));
                string current = Application.ExecutablePath;
                // Probe write access before stopping the running application.
                string probe = Path.Combine(Path.GetDirectoryName(current), ".MicndVol-" + Guid.NewGuid().ToString("N"));
                using (File.Create(probe)) { }
                File.Delete(probe);
                string helper = Path.Combine(folder, "MicndVol.Updater.exe");
                File.Copy(current, helper);
                Process.Start(new ProcessStartInfo(helper,
                    "--apply-update " + Quote(current) + " " + Process.GetCurrentProcess().Id + " " + expected)
                    { UseShellExecute = false, CreateNoWindow = true });
                launched = true;
                Application.ExitThread();
            }
            finally
            {
                if (!launched) Directory.Delete(folder, true);
            }
        }
        catch (Exception error)
        {
            if (!disposed && (manual || busy && menu.Text == Ui.Text("Загрузка обновления…", "Downloading update…")))
                MessageBox.Show(Ui.Text("Не удалось обновить MicndVol.\n\n", "Could not update MicndVol.\n\n") + error.Message,
                    "MicndVol", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            busy = false;
            if (!disposed)
            {
                menu.Enabled = true;
                menu.Text = Ui.Text("Проверить обновления", "Check for updates");
            }
        }
    }

    private static Asset FindAsset(Release release, string name)
    {
        foreach (Asset asset in release.assets ?? new Asset[0])
            if (asset.name == name) return asset;
        throw new InvalidDataException(Ui.Text("В релизе отсутствует ", "The release is missing ") + name + ".");
    }

    private static void ValidateAsset(Asset asset, string tag)
    {
        string expected = "https://github.com/" + Repository + "/releases/download/" + tag + "/" + asset.name;
        if (!String.Equals(asset.browser_download_url, expected, StringComparison.Ordinal))
            throw new InvalidDataException(Ui.Text("Некорректный адрес обновления.", "Invalid update URL."));
    }

    private static bool IsHash(string value)
    {
        if (value.Length != 64) return false;
        foreach (char character in value)
            if (!Uri.IsHexDigit(character)) return false;
        return true;
    }

    private static string Quote(string value) { return "\"" + value + "\""; }

    internal static string Hash(string path)
    {
        using (var file = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
    }

    internal static void Apply(string[] args)
    {
        try
        {
            if (args.Length != 4 || !IsHash(args[3])) throw new InvalidDataException(Ui.Text("Некорректный запрос обновления.", "Invalid update request."));
            string target = Path.GetFullPath(args[1]);
            string directory = Path.GetDirectoryName(Application.ExecutablePath);
            string staged = Path.Combine(directory, "MicndVol.new.exe");
            if (String.Equals(target, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetFileName(target), "MicndVol.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Ui.Text("Некорректный путь программы.", "Invalid application path."));
            if (!String.Equals(Hash(staged), args[3], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Ui.Text("Файл обновления повреждён.", "The update file is corrupt."));
            AssemblyName.GetAssemblyName(staged);
            int parentId;
            if (!Int32.TryParse(args[2], out parentId)) throw new InvalidDataException(Ui.Text("Некорректный процесс.", "Invalid process."));
            try
            {
                using (Process parent = Process.GetProcessById(parentId))
                {
                    if (!String.Equals(parent.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(Ui.Text("Обновляется другое приложение.", "The running process is a different application."));
                    if (!parent.WaitForExit(30000)) throw new IOException(Ui.Text("Закройте MicndVol и повторите обновление.", "Close MicndVol and try again."));
                }
            }
            catch (ArgumentException) { } // The parent has already exited.

            bool acquired;
            using (var mutex = new Mutex(true, @"Local\MicndVol.Update", out acquired))
            {
                if (!acquired) throw new IOException(Ui.Text("Другое обновление уже выполняется.", "Another update is already in progress."));
                string replacement = target + ".new";
                string backup = target + ".bak";
                try
                {
                    File.Copy(staged, replacement, true);
                    bool replaced = false;
                    for (int attempt = 0; attempt < 20; attempt++)
                    {
                        try
                        {
                            File.Replace(replacement, target, backup, true);
                            replaced = true;
                            break;
                        }
                        catch (IOException)
                        {
                            if (attempt == 19) throw;
                            Thread.Sleep(250);
                        }
                    }
                    if (!replaced) throw new IOException(Ui.Text("Не удалось заменить программу.", "Could not replace the application."));
                    try
                    {
                        Process.Start(new ProcessStartInfo(target) { WorkingDirectory = Path.GetDirectoryName(target) });
                    }
                    catch
                    {
                        File.Copy(backup, target, true);
                        throw;
                    }
                    File.Delete(staged);
                }
                finally
                {
                    if (File.Exists(replacement)) File.Delete(replacement);
                }
            }
        }
        catch (Exception error)
        {
            MessageBox.Show(Ui.Text("Обновление не установлено.\n\n", "The update could not be installed.\n\n") + error.Message +
                Ui.Text("\n\nПрежняя версия и настройки сохранены.", "\n\nYour previous version and settings were kept."), "MicndVol", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    public void Dispose()
    {
        disposed = true;
        client.Dispose();
    }

    public sealed class Release
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public Asset[] assets { get; set; }
    }

    public sealed class Asset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
    }
}
