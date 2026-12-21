using System;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

internal sealed class Processor : IDisposable
{
    const string Lib = "webrtc-apm.dll";
    [DllImport(Lib)] static extern IntPtr webrtc_apm_create();
    [DllImport(Lib)] static extern void webrtc_apm_destroy(IntPtr a);
    [DllImport(Lib)] static extern IntPtr webrtc_apm_config_create();
    [DllImport(Lib)] static extern void webrtc_apm_config_destroy(IntPtr c);
    [DllImport(Lib)] static extern void webrtc_apm_config_set_echo_canceller(IntPtr c,int enabled,int mobile);
    [DllImport(Lib)] static extern void webrtc_apm_config_set_noise_suppression(IntPtr c,int enabled,int level);
    [DllImport(Lib)] static extern int webrtc_apm_apply_config(IntPtr a,IntPtr c);
    [DllImport(Lib)] static extern IntPtr webrtc_apm_stream_config_create(int rate,UIntPtr channels);
    [DllImport(Lib)] static extern void webrtc_apm_stream_config_destroy(IntPtr s);
    [DllImport(Lib)] static extern void webrtc_apm_set_stream_delay_ms(IntPtr a,int ms);
    [DllImport(Lib)] static extern int webrtc_apm_process_stream(IntPtr a,ref IntPtr input,IntPtr s,IntPtr t,ref IntPtr output);
    [DllImport(Lib)] static extern int webrtc_apm_process_reverse_stream(IntPtr a,ref IntPtr input,IntPtr s,IntPtr t,ref IntPtr output);
    IntPtr apm = webrtc_apm_create();
    IntPtr stream = webrtc_apm_stream_config_create(48000,(UIntPtr)1);
    public Processor(bool echo,bool noise)
    {
        IntPtr config = webrtc_apm_config_create();
        try {
            webrtc_apm_config_set_echo_canceller(config,echo?1:0,0);
            webrtc_apm_config_set_noise_suppression(config,noise?1:0,2);
            Check(webrtc_apm_apply_config(apm,config));
        } finally { webrtc_apm_config_destroy(config); }
    }
    static void Check(int result) { if(result!=0) throw new InvalidOperationException("WebRTC: "+result); }
    public unsafe void Process(float[] reference,float[] voice)
    {
        fixed(float* r=reference,v=voice) {
            IntPtr render=(IntPtr)r, capture=(IntPtr)v;
            Check(webrtc_apm_process_reverse_stream(apm,ref render,stream,stream,ref render));
            webrtc_apm_set_stream_delay_ms(apm,0);
            Check(webrtc_apm_process_stream(apm,ref capture,stream,stream,ref capture));
        }
    }
    public void Dispose() {
        webrtc_apm_stream_config_destroy(stream);
        webrtc_apm_destroy(apm);
    }
}

internal sealed class VoiceRoute : IDisposable
{
    readonly object gate = new object();
    readonly float[] reference = new float[480], voice = new float[480];
    readonly byte[] stereo = new byte[480*8];
    readonly System.Collections.Generic.Queue<float> playback = new System.Collections.Generic.Queue<float>();
    readonly BufferedWaveProvider buffer = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000,2));
    WasapiCapture mic, loop;
    WasapiOut output;
    Processor processor;
    bool closed;
    public volatile string Error;
    public volatile int Frames;
    public readonly string Key;
    public VoiceRoute(string key,string input,string speakers,string cable,bool echo,bool noise)
    {
        Key=key;
        try {
            processor=new Processor(echo,noise);
            using(var devices=new MMDeviceEnumerator()) {
                mic=new WasapiCapture(devices.GetDevice(input),true,30);
                if(echo) loop=new WasapiLoopbackCapture(devices.GetDevice(speakers));
                output=new WasapiOut(devices.GetDevice(cable),AudioClientShareMode.Shared,true,30);
            }
            buffer.BufferDuration=TimeSpan.FromMilliseconds(160);
            output.Init(buffer);
            output.PlaybackStopped+=Stopped;
            output.Play();
            if(loop!=null) Start(loop,true);
            Start(mic,false);
        } catch { Dispose(); throw; }
    }
    void Stopped(object sender,StoppedEventArgs args) {
        if(!closed) Error=args.Exception==null?"WASAPI":args.Exception.Message;
    }
    void Start(WasapiCapture source,bool render)
    {
        WaveFormat format=source.WaveFormat;
        if(format.Encoding!=WaveFormatEncoding.IeeeFloat || format.BitsPerSample!=32)
            throw new InvalidOperationException(format.ToString());
        int phase=0, index=0;
        source.RecordingStopped+=Stopped;
        source.DataAvailable+=delegate(object sender,WaveInEventArgs data) {
            lock(gate) {
                if(closed || Error!=null) return;
                try {
                    for(int i=0;i+format.BlockAlign<=data.BytesRecorded;i+=format.BlockAlign) {
                        float sample=BitConverter.ToSingle(data.Buffer,i);
                        if(format.Channels>1) sample=(sample+BitConverter.ToSingle(data.Buffer,i+4))*0.5f;
                        phase+=48000;
                        while(phase>=format.SampleRate) {
                            phase-=format.SampleRate;
                            if(render) {
                                playback.Enqueue(sample);
                                if(playback.Count>4800) playback.Dequeue();
                            } else {
                                voice[index++]=sample;
                                if(index==480) { WriteFrame(); index=0; }
                            }
                        }
                    }
                } catch(Exception ex) { Error=ex.Message; }
            }
        };
        source.StartRecording();
    }
    unsafe void WriteFrame()
    {
        for(int i=0;i<480;i++) reference[i]=playback.Count==0?0:playback.Dequeue();
        processor.Process(reference,voice);
        fixed(byte* destination=stereo) {
            float* samples=(float*)destination;
            for(int i=0;i<480;i++) samples[2*i]=samples[2*i+1]=voice[i];
        }
        if(buffer.BufferedDuration.TotalMilliseconds>120) buffer.ClearBuffer();
        buffer.AddSamples(stereo,0,stereo.Length);
        Frames++;
    }
    public void Dispose() {
        lock(gate) { closed=true; }
        if(mic!=null) mic.Dispose();
        if(loop!=null) loop.Dispose();
        if(output!=null) output.Dispose();
        if(processor!=null) processor.Dispose();
    }
}
