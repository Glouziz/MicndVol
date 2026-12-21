using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;

class Setup
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        bool withCable=args.Length==1 && args[0]=="--local-voice";
        if(!withCable) {
            using(var form=new Form { Text="MicndVol " + Application.ProductVersion,ClientSize=new Size(455,275),
                StartPosition=FormStartPosition.CenterScreen,Font=new Font("Segoe UI",10),
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false }) {
                var heading=new Label {Text="Установка MicndVol",Font=new Font(form.Font,FontStyle.Bold)};
                heading.SetBounds(23,20,390,30);
                var option=new CheckBox {Text="Добавить эхоподавление и шумоподавление"};
                option.SetBounds(23,62,390,32);
                var info=new Label {Text="Вход CABLE Output получит имя «Микрофон (MicndVol)». Установка драйвера VB-CABLE от VB-Audio требует прав администратора. Donationware · www.vb-cable.com"};
                info.SetBounds(26,99,405,115);
                var button=new Button {Text="Установить",DialogResult=DialogResult.OK};
                button.SetBounds(285,221,145,35);
                if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru")
                {
                    heading.Text = "Install MicndVol";
                    option.Text = "Add echo cancellation and noise suppression";
                    info.Text = "CABLE Output will appear as Microphone (MicndVol). Installing VB-CABLE by VB-Audio requires administrator access. Donationware · www.vb-cable.com";
                    button.Text = "Install";
                }
                form.Controls.AddRange(new Control[]{heading,option,info,button});
                if(form.ShowDialog()!=DialogResult.OK)return;
                withCable=option.Checked;
            }
        }
        try {
            using(var instance=new System.Threading.Mutex(false,@"Local\MicVol.Tray")) {
                if(!instance.WaitOne(0)) throw new InvalidOperationException("Сначала закройте MicndVol через меню значка в трее.");
                instance.ReleaseMutex();
            }
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","MicndVol");
            Directory.CreateDirectory(dir);
            foreach(string file in new[]{"ThirdPartyNotices.txt","NAudio.dll","webrtc-apm.dll","MicndVol.exe"}) {
                string dest=Path.Combine(dir,file);
                using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream(file))
                using(var target=File.Create(dest+".new")) data.CopyTo(target);
                if(File.Exists(dest)) File.Replace(dest+".new",dest,null);
                else File.Move(dest+".new",dest);
            }
            string app=Path.Combine(dir,"MicndVol.exe");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"MicndVol.lnk"));
            shortcut.TargetPath=app;
            shortcut.WorkingDirectory=dir;
            shortcut.Save();
            string startup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"MicndVol.lnk");
            if(File.Exists(startup)) {
                dynamic login=shell.CreateShortcut(startup);
                if(String.Equals(Path.GetFileName((string)login.TargetPath),"MicndVol.exe",StringComparison.OrdinalIgnoreCase)) {
                    login.TargetPath=app;
                    login.WorkingDirectory=dir;
                    login.Save();
                }
            }
            Process.Start(app,withCable?"--install-voice":"");
        } catch(Exception error) { MessageBox.Show(error.Message,"MicndVol"); Environment.ExitCode=1; }
    }
}
