using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Shared;

public partial class MainWindow
{
    LibVLC? videoEngine;
    readonly object engineLock=new();
    LibVLC Engine(){
        lock(engineLock){
            if(videoEngine==null){Core.Initialize();videoEngine=new LibVLC("--no-video-title-show","--no-metadata-network-access","--no-media-library","--no-snapshot-preview","--no-osd","--no-sub-autodetect-file");}
            return videoEngine;
        }
    }
    sealed class LocalVideo : IDisposable {
        public readonly MediaPlayer Player;
        readonly Media media;
        readonly IntPtr buffer;
        readonly byte[] pixels;
        readonly object gate=new();
        public readonly int Width,Height;
        public readonly long Duration;
        volatile bool hasFrame;
        public bool HasFrame=>hasFrame;
        public LocalVideo(LibVLC engine,string path,int maxWidth){
            media=new Media(engine,path,FromType.FromPath);
            media.Parse(MediaParseOptions.ParseLocal,5000).GetAwaiter().GetResult();
            var track=media.Tracks.FirstOrDefault(t=>t.TrackType==TrackType.Video);
            int w=(int)track.Data.Video.Width,h=(int)track.Data.Video.Height;
            if(w<=0||h<=0){media.Dispose();throw new InvalidDataException("動画の解像度を取得できません");}
            double scale=Math.Min(1,Math.Min((double)maxWidth/w,2048.0/h));
            Width=Math.Max(1,(int)(w*scale));Height=Math.Max(1,(int)(h*scale));Duration=media.Duration;
            pixels=new byte[checked(Width*Height*4)];buffer=Marshal.AllocHGlobal(pixels.Length);
            Player=new MediaPlayer(engine);
            Player.SetVideoFormat("RV32",(uint)Width,(uint)Height,(uint)(Width*4));
            Player.SetVideoCallbacks((opaque,planes)=>{Marshal.WriteIntPtr(planes,buffer);return IntPtr.Zero;},null,(opaque,picture)=>{
                lock(gate){Marshal.Copy(buffer,pixels,0,pixels.Length);hasFrame=true;}
            });
            Player.Media=media;Player.Mute=true;
        }
        public bool CopyTo(WriteableBitmap target){
            lock(gate){
                if(!HasFrame)return false;
                using var fb=target.Lock();
                for(int y=0;y<Height;y++)Marshal.Copy(pixels,y*Width*4,IntPtr.Add(fb.Address,y*fb.RowBytes),Width*4);
                return true;
            }
        }
        public void Dispose(){Player.Stop();Player.Dispose();media.Dispose();Marshal.FreeHGlobal(buffer);}
    }
    static WriteableBitmap FrameBitmap(LocalVideo v)=>new(new PixelSize(v.Width,v.Height),new Vector(96,96),PixelFormat.Bgra8888,AlphaFormat.Opaque);
    async Task<(Bitmap Bitmap,long Duration)> VideoThumbnail(string path,CancellationToken token){
        var v=await Task.Run(()=>new LocalVideo(Engine(),path,1024),token);
        try{
        await Task.Run(()=>{
            if(!v.Player.Play())throw new InvalidDataException("動画を再生できません");
            var until=DateTime.UtcNow.AddSeconds(5);
            while(!v.HasFrame&&DateTime.UtcNow<until){token.ThrowIfCancellationRequested();Thread.Sleep(40);}
            if(!v.HasFrame)throw new InvalidDataException("動画フレームを取得できません");
            if(v.Duration>0){v.Player.Time=(long)(v.Duration*0.1);Thread.Sleep(350);}
            token.ThrowIfCancellationRequested();
        },token);
        var b=FrameBitmap(v);v.CopyTo(b);return(b,v.Duration);
        }finally{await Task.Run(()=>v.Dispose());}
    }
    LocalVideo? activeVideo;
    WriteableBitmap? videoFrame;
    readonly DispatcherTimer videoTimer=new(){Interval=TimeSpan.FromMilliseconds(40)};
    readonly Button playPause=new(){Content="一時停止"};
    readonly CheckBox muteVideo=new(){Content="ミュート",IsChecked=true};
    readonly CheckBox loopVideo=new(){Content="ループ",IsChecked=true};
    readonly ComboBox videoSpeed=new(){ItemsSource=new double[]{0.5,1,1.5,2,3,4},SelectedIndex=3};
    readonly Slider videoSeek=new(){Minimum=0,Maximum=100,Width=150};
    readonly StackPanel videoBar=new(){Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=4,IsVisible=false};
    bool updatingSeek;
    long videoInteractionVersion;
    Control BuildVideoBar(){
        videoBar.Children.Add(playPause);videoBar.Children.Add(videoSeek);videoBar.Children.Add(videoSpeed);videoBar.Children.Add(muteVideo);videoBar.Children.Add(loopVideo);
        playPause.Click+=(_,_)=>ToggleVideoPlayback();
        muteVideo.IsCheckedChanged+=(_,_)=>{if(activeVideo!=null)activeVideo.Player.Mute=muteVideo.IsChecked==true;};
        videoSpeed.SelectionChanged+=(_,_)=>{videoInteractionVersion++;if(activeVideo!=null&&videoSpeed.SelectedItem is double speed)activeVideo.Player.SetRate((float)speed);};
        videoSeek.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty&&!updatingSeek&&activeVideo!=null&&activeVideo.Duration>0){videoInteractionVersion++;activeVideo.Player.Time=(long)(activeVideo.Duration*videoSeek.Value/100);}};
        videoTimer.Tick+=(_,_)=>{
            var v=activeVideo;if(v==null||videoFrame==null)return;
            if(v.CopyTo(videoFrame))previewImage.InvalidateVisual();
            if(v.Player.State==VLCState.Ended&&loopVideo.IsChecked==true){v.Player.Stop();v.Player.Play();if(videoSpeed.SelectedItem is double speed)v.Player.SetRate((float)speed);}
            playPause.Content=v.Player.IsPlaying?"一時停止":"再生";
            updatingSeek=true;if(v.Duration>0)videoSeek.Value=Math.Clamp(v.Player.Time*100.0/v.Duration,0,100);updatingSeek=false;
        };
        return videoBar;
    }
    void ToggleVideoPlayback(){
        videoInteractionVersion++;var v=activeVideo;if(v==null)return;
        if(v.Player.IsPlaying)v.Player.SetPause(true);
        else if(v.Player.State==VLCState.Paused)v.Player.SetPause(false);
        else if(v.Player.State==VLCState.Ended||v.Player.State==VLCState.Stopped){v.Player.Stop();v.Player.Play();if(videoSpeed.SelectedItem is double speed)v.Player.SetRate((float)speed);}
    }
    Task videoRelease=Task.CompletedTask;
    void StopVideo(){
        videoTimer.Stop();videoBar.IsVisible=false;
        var v=activeVideo;activeVideo=null;videoFrame=null;
        if(v!=null){var prior=videoRelease;videoRelease=Task.Run(async()=>{await prior;v.Dispose();});}
    }
    async void OpenVideo(string path,int version,PreviewRestore? restore=null){
        previewInfo.Text="動画読み込み中";
        try{
            await videoRelease;
            if(version!=previewVersion)return;
            var v=await Task.Run(()=>new LocalVideo(Engine(),path,1920));
            if(version!=previewVersion){await Task.Run(()=>v.Dispose());return;}
            activeVideo=v;videoFrame=FrameBitmap(v);original=videoFrame;previewImage.Source=videoFrame;
            videoBar.IsVisible=true;FitPreview();RestorePreview(restore);
            v.Player.Mute=muteVideo.IsChecked==true;
            if(!v.Player.Play())throw new InvalidDataException("再生開始に失敗しました");
            if(videoSpeed.SelectedItem is double speed)v.Player.SetRate((float)speed);
            videoTimer.Start();
            if(restore?.Time is long time&&time>=0){long interaction=videoInteractionVersion;for(int attempt=0;attempt<50&&!v.HasFrame;attempt++){await Task.Delay(40);if(version!=previewVersion||activeVideo!=v||interaction!=videoInteractionVersion)return;}if(version!=previewVersion||activeVideo!=v||interaction!=videoInteractionVersion)return;if(v.HasFrame){if(v.Duration>0)v.Player.Time=Math.Clamp(time,0,Math.Max(0,v.Duration-1));if(restore.Paused)v.Player.SetPause(true);}}
        }catch(Exception){if(version==previewVersion){ClearPreview();previewInfo.Text="動画を読み込めません："+Path.GetFileName(path);}}
    }
}
