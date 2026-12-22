using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed partial class TrayWindow
{
    readonly ComboBox sourceCombo = new ComboBox();
    readonly Label sourceLabel = new Label();
    readonly Button levelsTab=new Button(), voiceTab=new Button(), installCable=new Button();
    readonly CheckBox echo=new CheckBox(), noise=new CheckBox();
    readonly Label routeInfo=new Label(), destination=new Label();
    readonly VolumeSlider processedVolume = new VolumeSlider();
    readonly CheckBox processedLock = new CheckBox();
    readonly Label processedTitle = new Label(), processedPercent = new Label();
    const string ProcessedSettings = @"Software\MicVol\Processed";
    string processedId;
    int processedTarget = 100;
    bool restoringProcessed;
    Control[] levelControls, voiceControls;
    VoiceRoute route;
    bool processingPage;
    const string Settings=@"HKEY_CURRENT_USER\Software\MicVol";

    void ConfigureVoice()
    {
        levelControls=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Cast<Control>(Controls));
        ConfigureTab(levelsTab,Ui.Text("Звук","Audio"),122,68,false);
        ConfigureTab(voiceTab,Ui.Text("Обработка","Processing"),194,116,true);
        echo.Text=Ui.Text("Эхоподавление","Echo cancellation");
        noise.Text=Ui.Text("Шумоподавление","Noise suppression");
        sourceLabel.Text = Ui.Text("Физический микрофон для обработки", "Physical microphone for processing");
        sourceLabel.SetBounds(27,56,326,22);
        ConfigureCombo(sourceCombo, 78, Flow.Capture);
        sourceCombo.AccessibleName = sourceLabel.Text;
        echo.SetBounds(27,111,156,26);
        noise.SetBounds(184,111,169,26);
        routeInfo.SetBounds(27,138,326,22);
        routeInfo.AutoEllipsis = true;
        destination.SetBounds(27,162,326,59);
        processedTitle.Text = Ui.Text("Громкость обработанного микрофона", "Processed microphone volume");
        processedTitle.SetBounds(27,244,268,24);
        processedPercent.SetBounds(295,244,58,24);
        processedPercent.TextAlign = ContentAlignment.TopRight;
        processedVolume.SetBounds(27,272,326,33);
        processedVolume.AccessibleName = processedTitle.Text;
        processedLock.SetBounds(27,314,326,30);
        processedLock.Text = Ui.Text("Зафиксировать громкость", "Lock volume");
        processedVolume.Scroll += delegate { SaveProcessedVolume(); };
        processedLock.CheckedChanged += delegate { if (!restoringProcessed) SaveProcessedVolume(); };
        installCable.SetBounds(27,320,326,34);
        installCable.Text=Ui.Text("Установить VB-CABLE","Install VB-CABLE");
        installCable.FlatStyle=FlatStyle.Flat;
        installCable.Click+=delegate {
            try { Cable.Install(); }
            catch(Exception ex) { MessageBox.Show(ex.Message,"MicndVol"); }
            RefreshVoice();
        };
        voiceControls=new Control[]{sourceLabel,sourceCombo,echo,noise,routeInfo,destination,installCable,processedTitle,processedPercent,processedVolume,processedLock};
        Controls.AddRange(voiceControls);
        echo.Checked=Equals(Registry.GetValue(Settings,"Echo",0),1);
        noise.Checked=Equals(Registry.GetValue(Settings,"Noise",0),1);
        echo.CheckedChanged+=ChangeProcessing;
        noise.CheckedChanged+=ChangeProcessing;
        SelectPage(false);
    }
    void ConfigureTab(Button tab,string caption,int x,int width,bool processing)
    {
        tab.Text=caption;
        tab.SetBounds(x,8,width,34);
        tab.FlatStyle=FlatStyle.Flat;
        tab.FlatAppearance.BorderSize=0;
        tab.Click+=delegate { SelectPage(processing); };
        Controls.Add(tab);
    }
    void SelectPage(bool processing)
    {
        HideFixationTip();
        processingPage=processing;
        foreach(Control item in levelControls)
            if(item.Top>close.Bottom && item!=status) item.Visible=!processing;
        foreach(Control item in voiceControls) item.Visible=processing;
        ApplyTheme();
        RefreshVoice();
    }
    void ChangeProcessing(object sender,EventArgs e)
    {
        Registry.SetValue(Settings,"Echo",echo.Checked?1:0);
        Registry.SetValue(Settings,"Noise",noise.Checked?1:0);
        RefreshVoice();
    }
    void SaveProcessedVolume()
    {
        if (processedId == null) return;
        Run(delegate
        {
            processedTarget = audio.Volume(processedId, processedVolume.Value);
            processedPercent.Text = processedTarget + "%";
            using (var key = Registry.CurrentUser.CreateSubKey(ProcessedSettings))
            {
                key.SetValue("Volume", processedTarget);
                key.SetValue("Locked", processedLock.Checked ? 1 : 0);
            }
        });
    }

    void UpdateProcessedVolume(Device output, bool ready, bool enabled)
    {
        processedTitle.Visible = processedPercent.Visible = processedVolume.Visible =
            processedLock.Visible = processingPage && ready;
        processedVolume.Enabled = processedLock.Enabled = enabled && ready;
        if (!enabled || !ready) processedId = null;
        if (!ready) return;

        if (processedId != output.Id)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(ProcessedSettings))
            {
                int level = key == null ? 100 : (key.GetValue("Volume") as int? ?? 100);
                processedTarget = level >= 0 && level <= 100 ? level : 100;
                restoringProcessed = true;
                try { processedLock.Checked = key == null || !Equals(key.GetValue("Locked"), 0); }
                finally { restoringProcessed = false; }
            }
            if (enabled)
            {
                processedTarget = audio.Volume(output.Id, processedTarget);
                processedId = output.Id;
            }
        }
        if (processedVolume.Capture) return;
        int actual = enabled ? audio.Volume(output.Id, null) : processedTarget;
        if (enabled && processedLock.Checked && actual != processedTarget)
            actual = audio.Volume(output.Id, processedTarget);
        processedVolume.Value = actual;
        processedPercent.Text = actual + "%";
    }

    void StopVoice()
    {
        if(route!=null) { route.Dispose(); route=null; }
    }
    void RefreshVoice()
    {
        bool enabled=echo.Checked||noise.Checked;
        if (!enabled) { StopVoice(); processedId = null; }
        if(!enabled && (!processingPage || !Visible)) return;
        try {
            Device input=Cable.Find(audio,Flow.Render), output=Cable.Find(audio,Flow.Capture);
            bool ready=input!=null && output!=null;
            installCable.Visible=processingPage && !ready;
            UpdateProcessedVolume(output, ready, enabled);
            destination.Text=ready ? Ui.Text("В игре, программе или настройках\nввода Windows выбери:\n","Select in the game, app or Windows\ninput settings:\n")+output.Name :
                Ui.Text("Для передачи голоса в игру нужен VB-CABLE от VB-Audio. Donationware · www.vb-cable.com","Requires VB-CABLE by VB-Audio. Donationware · www.vb-cable.com");
            if(!enabled || !ready) {
                StopVoice();
                routeInfo.Text=enabled?Ui.Text("Ожидание VB-CABLE","Waiting for VB-CABLE"):Ui.Text("Обработка выключена","Processing is off");
                return;
            }
            if(microphoneId==null || microphoneId==output.Id || speakerId==input.Id || (echo.Checked && speakerId==null)) {
                StopVoice();
                routeInfo.Text=Ui.Text("Выбери микрофон и устройство вывода.","Select a microphone and playback device.");
                return;
            }
            string key=microphoneId+speakerId+input.Id+echo.Checked+noise.Checked;
            if(route!=null && (route.Key!=key || route.Error!=null)) StopVoice();
            if(route==null) route=new VoiceRoute(key,microphoneId,speakerId,input.Id,echo.Checked,noise.Checked);
            routeInfo.Text=route.Frames>0?Ui.Text("Обработка активна","Processing active"):Ui.Text("Запуск…","Starting…");
        } catch(Exception error) { StopVoice(); routeInfo.Text=error.Message; }
    }
}
