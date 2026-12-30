// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Web.WebView2.Core;
using Wonder.Core;

namespace Wonder.Desktop;

/// <summary>The host supplies the entire document. Only media bytes and numeric cue times enter the renderer.</summary>
internal sealed class CourseVideoView(Func<FileStream> openFile, string file, int[] starts,
    Action<int> stepChanged, Action unavailable) : NativeControlHost, IDisposable
{
    private const string Page = "https://course.wonder.invalid/player";
    private const string Media = "https://course.wonder.invalid/video";
    private CoreWebView2Controller? _controller;
    private FileStream? _file;
    private nint _child;
    private int _generation, _index, _revision;
    private bool _visible = true, _ready, _disposed, _practice, _play;
    private double _speed = 1;

    internal void ShowVideo(bool visible)
    {
        if (!visible) Pause();
        IsVisible = _visible = visible;
        if (_controller is not null) _controller.IsVisible = visible;
        if (visible) Dispatcher.UIThread.Post(Resize);
    }

    internal void Seek(int index, bool play)
    {
        _index = index; _play = play && _visible;
        _revision++;
        Send(new { index, play = _play, revision = _revision });
    }
    internal void Pause() { _play = false; Send(new { pause = true }); }
    internal void SetPractice(bool value) { _practice = value; Send(new { practice = value }); }
    internal void SetSpeed(double value) { _speed = value; Send(new { speed = value }); }

    private void Send(object data)
    {
        if (!_ready || _controller is null) return;
        // A native playback button is outside the HTML document. Dispatch the player's own
        // command on that document, including on a first run with no prior web interaction.
        _ = ApplyAsync(_controller.CoreWebView2, JsonSerializer.Serialize(data), _generation);
    }

    private async Task ApplyAsync(CoreWebView2 player, string numericCommand, int generation)
    {
        try
        {
            // All callers supply only locally constructed properties containing numbers or booleans.
            await player.ExecuteScriptAsync("window.wonderPlayer(" + numericCommand + ")");
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            Fail(generation);
        }
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var child = base.CreateNativeControlCore(parent);
        _child = child.Handle;
        if (!_disposed) _ = InitializeAsync(_child, ++_generation);
        return child;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        Stop();
        base.DestroyNativeControlCore(control);
    }

    private async Task InitializeAsync(nint child, int generation)
    {
        try
        {
            var media = await Task.Run(openFile);
            if (generation != _generation) { media.Dispose(); return; }
            _file = media;
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Wonder", "CourseWebView");
            var environment = await CoreWebView2Environment.CreateAsync(null, directory,
                new("--disable-background-networking --disable-sync"));
            if (generation != _generation) return;
            var controller = await environment.CreateCoreWebView2ControllerAsync(child);
            if (generation != _generation) { controller.Close(); return; }
            _controller = controller;
            controller.IsVisible = _visible;
            var web = controller.CoreWebView2;
            var settings = web.Settings;
            settings.AreDefaultContextMenusEnabled = settings.AreDevToolsEnabled = false;
            settings.AreHostObjectsAllowed = settings.IsStatusBarEnabled = settings.IsZoomControlEnabled = false;
            settings.IsPasswordAutosaveEnabled = settings.IsGeneralAutofillEnabled = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.NavigationStarting += (_, e) => e.Cancel = e.Uri != Page;
            web.DownloadStarting += (_, e) => e.Cancel = true;
            web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            web.WebResourceRequested += (_, e) =>
            {
                if (generation != _generation) return;
                try { e.Response = Respond(environment, e.Request); }
                catch (Exception error) when (error is IOException or COMException or InvalidOperationException)
                {
                    e.Response = environment.CreateWebResourceResponse(null, 500, "Read error", "");
                    Fail(generation);
                }
            };
            web.WebMessageReceived += (_, e) =>
            {
                if (generation != _generation || e.Source != Page) return;
                var message = e.TryGetWebMessageAsString();
                if (message == "ready")
                {
                    _ready = true;
                    Send(new { starts, index = _index, play = _play, speed = _speed, practice = _practice, revision = _revision });
                }
                else if (message == "error") Fail(generation);
                else if (_visible && message.Split(':') is [var version, var step] &&
                    int.TryParse(version, out var revision) && revision == _revision &&
                    int.TryParse(step, out var index) && (uint)index < starts.Length && index != _index)
                {
                    _index = index;
                    stepChanged(index);
                }
            };
            web.NavigationCompleted += (_, e) => { if (!e.IsSuccess) Fail(generation); };
            web.ProcessFailed += (_, _) => Fail(generation);
            Resize();
            web.Navigate(Page);
        }
        catch (Exception error)
        {
            if (generation != _generation) return;
            LauncherDiagnostics.Warn("CourseVideo", error);
            Fail(generation);
        }
    }

    private CoreWebView2WebResourceResponse Respond(CoreWebView2Environment environment, CoreWebView2WebResourceRequest request)
    {
        if (request.Uri == Page && request.Method == "GET")
            return environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(Document)), 200, "OK",
                "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        if (request.Uri != Media || _file is null || request.Method != "GET")
            return environment.CreateWebResourceResponse(null, 404, "Not found", "");
        var size = _file.Length;
        var range = request.Headers.Contains("Range") ? request.Headers.GetHeader("Range") : null;
        if (CourseMedia.SelectRange(range, size) is not { } part)
            return environment.CreateWebResourceResponse(null, 416, "Range Not Satisfiable", $"Content-Range: bytes */{size}");
        var type = file.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) ? "video/webm" : "video/mp4";
        var headers = $"Content-Type: {type}\r\nCache-Control: no-store\r\nAccept-Ranges: bytes\r\nContent-Length: {part.Length}";
        if (range is not null) headers += $"\r\nContent-Range: bytes {part.Start}-{part.Start + part.Length - 1}/{size}";
        return environment.CreateWebResourceResponse(new CourseMedia(_file.SafeFileHandle, part.Start, part.Length),
            range is null ? 200 : 206, range is null ? "OK" : "Partial Content", headers);
    }

    private void Fail(int generation) => Dispatcher.UIThread.Post(() =>
    {
        if (_disposed || generation != _generation) return;
        Stop();
        unavailable();
    });

    protected override Avalonia.Size ArrangeOverride(Avalonia.Size size)
    {
        Dispatcher.UIThread.Post(Resize, DispatcherPriority.Background);
        return base.ArrangeOverride(size);
    }

    private void Resize()
    {
        if (_controller is not null && GetClientRect(_child, out var bounds))
            _controller.Bounds = new Rectangle(0, 0, bounds.Right, bounds.Bottom);
    }

    private void Stop()
    {
        _generation++;
        _ready = false;
        var controller = _controller; _controller = null;
        try { controller?.Close(); }
        catch (COMException) { }
        _file?.Dispose(); _file = null;
    }

    public void Dispose() { _disposed = true; Stop(); }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out NativeRect bounds);

    private const string Document = """
        <!doctype html><html><head>
        <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; media-src 'self'">
        <style>html,body,video{background:#081522;width:100%;height:100%;margin:0;display:block}video{object-fit:contain}</style>
        </head><body><video controls controlslist="nodownload noplaybackrate noremoteplayback nofullscreen" disablepictureinpicture playsinline></video>
        <script>
        const v=document.querySelector('video'), bridge=window.chrome.webview;
        let cues=[], index=0, revision=0, practice=false, pausedAt=-1, timer=0, pending=null;
        function tick(){
          clearTimeout(timer);
          if(v.seeking || !cues.length || pending) return;
          const ms=v.currentTime*1000;
          let cursor=cues.length-1;
          while(cursor>0 && cues[cursor]>ms+1) cursor--;
          if(cursor!==index){
            index=cursor;
            bridge.postMessage(revision+':'+index);
          }
          if(v.paused || !practice || pausedAt===index || index+1===cues.length) return;
          const remaining=cues[index+1]-ms-Math.min(300,(cues[index+1]-cues[index])*.05);
          if(remaining<15){pausedAt=index;v.pause();return}
          timer=setTimeout(tick,Math.max(15,remaining/v.playbackRate));
        }
        function seek(){
          if(!pending || !v.readyState) return;
          const cmd=pending; pending=null;
          index=cmd.index; pausedAt=-1;
          v.currentTime=(cues[index]+3)/1000;
          if(cmd.play) v.play().catch(()=>{}); else v.pause();
        }
        window.wonderPlayer=m=>{
          if(m.starts)cues=m.starts;
          if(m.speed)v.playbackRate=m.speed;
          if('practice' in m){practice=m.practice;pausedAt=-1}
          if('index' in m){pending=m;revision=m.revision;seek()}
          if(m.pause){if(pending)pending.play=false;v.pause()}
          tick();
        };
        v.onloadedmetadata=seek;
        v.onseeking=()=>{pausedAt=-1;clearTimeout(timer)};
        v.onseeked=v.ontimeupdate=v.onplaying=v.onpause=v.onratechange=tick;
        v.onerror=()=>bridge.postMessage('error');
        bridge.postMessage('ready');
        v.src='/video';
        </script></body></html>
        """;
}
