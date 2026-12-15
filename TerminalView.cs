using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ClaudeCodeGraphicalCLI;

/// <summary>Eingebettetes Terminal: xterm.js in WebView2, angebunden an eine ConPTY-Sitzung.</summary>
public class TerminalView : Grid
{
    static Task<CoreWebView2Environment> envTask;
    static string html;

    readonly WebView2 wv = new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x1A, 0x19, 0x18), AllowDrop = false };
    readonly ConcurrentQueue<byte[]> queue = new();
    readonly DispatcherTimer flush = new() { Interval = TimeSpan.FromMilliseconds(15) };
    PtySession pty;
    int cols = 100, rows = 30, fontSize = 14;
    bool ready;
    string commandLine, workDir; IDictionary<string, string> env;

    public event Action<int> ProcessExited;
    public event Action<string> FilesDropped;
    public bool Running => pty?.Running == true;

    public TerminalView()
    {
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1A, 0x19, 0x18));
        Children.Add(wv);
        flush.Tick += (_, _) => Flush();
    }

    static string Res(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    static string Html()
    {
        if (html != null) return html;
        html = @"<!DOCTYPE html><html><head><meta charset=""utf-8""><style>" + Res("web.xterm.css") + @"
html,body{margin:0;height:100%;background:#1A1918;overflow:hidden}
#t{position:absolute;left:14px;top:10px;right:2px;bottom:6px}
.xterm-viewport::-webkit-scrollbar{width:9px}
.xterm-viewport::-webkit-scrollbar-thumb{background:#4a4743;border-radius:5px}
.xterm-decoration{pointer-events:none}
.u-msg{background:rgba(217,119,87,.14);border-left:3px solid #D97757;border-radius:2px;box-sizing:border-box}
</style></head><body><div id=""t""></div>
<script>" + Res("web.xterm.js") + "</script><script>" + Res("web.addon-fit.js") + @"</script>
<script>
const post=m=>chrome.webview.postMessage(m);
const term=new Terminal({fontFamily:'""Cascadia Mono"",Consolas,monospace',fontSize:14,lineHeight:1.25,cursorBlink:true,scrollback:20000,allowProposedApi:true,
 theme:{background:'#1A1918',foreground:'#FAF9F5',cursor:'#D97757',cursorAccent:'#1A1918',selectionBackground:'#5a3a2e',
 black:'#1A1918',red:'#E5637E',green:'#7FD39B',yellow:'#E5B84B',blue:'#5B8DEF',magenta:'#B069E3',cyan:'#3FC1C9',white:'#D8D6CC',
 brightBlack:'#6b6862',brightRed:'#F08098',brightGreen:'#99E3B3',brightYellow:'#F2CB6E',brightBlue:'#7FA6F5',brightMagenta:'#C48BEE',brightCyan:'#66D4DB',brightWhite:'#FAF9F5'}});
const fit=new FitAddon.FitAddon();term.loadAddon(fit);term.open(document.getElementById('t'));
function doFit(){const e=document.getElementById('t');if(e.clientWidth<80||e.clientHeight<40)return;try{fit.fit();}catch(x){}}
new ResizeObserver(doFit).observe(document.body);
term.onData(d=>post({t:'in',d:d}));
/* Eigene Nachrichten (Zeilen mit dem Zeichen ❯) farbig hinterlegen, damit sie sich von Claudes Antworten abheben. */
const marks=new Map();let scanTimer=0;
function clearMarks(){marks.forEach(v=>v.d.dispose());marks.clear();}
function scanMsgs(full){
  const b=term.buffer.active,total=b.length,start=full?Math.max(0,total-1500):Math.max(0,total-80);
  const txt=i=>{const l=b.getLine(i);return l?l.translateToString(true):'';};
  const want=new Map();
  for(let i=start;i<total;i++){
    const s=txt(i);
    if(!/^\s{0,2}❯\s*\S/.test(s))continue;
    if(i>0&&/^\s*[─━]{8,}/.test(txt(i-1)))continue;
    let n=1;
    while(i+n<total){
      const t=txt(i+n),l=b.getLine(i+n);
      if(t.trim()===''||/^\s*[●✻✢✶✽·⎿└*]/.test(t))break;
      if((l&&l.isWrapped)||/^\s{2,}\S/.test(t))n++;else break;
    }
    want.set(i,n);i+=n-1;
  }
  marks.forEach((v,k)=>{if(k>=start&&(!want.has(k)||want.get(k)!==v.n)){v.d.dispose();marks.delete(k);}});
  want.forEach((n,k)=>{
    if(marks.has(k))return;
    const mk=term.registerMarker(k-(b.baseY+b.cursorY));if(!mk)return;
    const d=term.registerDecoration({marker:mk,x:0,width:term.cols,height:n,layer:'top'});if(!d)return;
    d.onRender(el=>el.classList.add('u-msg'));
    marks.set(k,{d:d,n:n});
  });
}
function scheduleScan(full){clearTimeout(scanTimer);scanTimer=setTimeout(()=>{try{scanMsgs(full);}catch(x){}},120);}
term.onWriteParsed(()=>scheduleScan(false));
term.onResize(()=>{clearMarks();scheduleScan(true);});
term.onResize(s=>post({t:'size',c:s.cols,r:s.rows}));
term.onTitleChange(t=>post({t:'title',v:t}));
term.attachCustomKeyEventHandler(e=>{
  if(e.type==='keydown'&&e.ctrlKey&&!e.shiftKey&&!e.altKey&&e.key.toLowerCase()==='c'&&term.hasSelection()){post({t:'copy',v:term.getSelection()});term.clearSelection();return false;}
  if(e.type==='keydown'&&e.ctrlKey&&e.shiftKey&&e.key.toLowerCase()==='c'){post({t:'copy',v:term.getSelection()});return false;}
  if(e.type==='keydown'&&e.ctrlKey&&e.shiftKey&&e.key.toLowerCase()==='v'){post({t:'paste'});return false;}
  return true;});
document.addEventListener('contextmenu',e=>{e.preventDefault();if(term.hasSelection()){post({t:'copy',v:term.getSelection()});term.clearSelection();}else post({t:'paste'});});
document.addEventListener('dragover',e=>e.preventDefault());
document.addEventListener('drop',e=>{e.preventDefault();if(e.dataTransfer&&e.dataTransfer.files.length)chrome.webview.postMessageWithAdditionalObjects({t:'drop'},e.dataTransfer.files);});
chrome.webview.addEventListener('message',e=>{
  const m=e.data;
  if(typeof m==='string'){const b=atob(m);const u=new Uint8Array(b.length);for(let i=0;i<b.length;i++)u[i]=b.charCodeAt(i);term.write(u);return;}
  if(m.cmd==='font'){term.options.fontSize=m.v;doFit();}
  else if(m.cmd==='focus'){term.focus();}
  else if(m.cmd==='paste'){term.paste(m.v);}
  else if(m.cmd==='fit'){doFit();}
});
doFit();post({t:'ready',c:term.cols,r:term.rows});term.focus();
</script></body></html>";
        return html;
    }

    static Task<CoreWebView2Environment> Env()
    {
        envTask ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClaudeCodeGraphicalCLI", "webview"));
        return envTask;
    }

    /// <summary>Terminal vorbereiten und den Prozess starten (sobald die Anzeige bereit ist).</summary>
    public async Task StartAsync(string cmd, string dir, IDictionary<string, string> environment)
    {
        commandLine = cmd; workDir = dir; env = environment;
        await wv.EnsureCoreWebView2Async(await Env());
        var s = wv.CoreWebView2.Settings;
        s.AreDefaultContextMenusEnabled = false; s.IsZoomControlEnabled = false; s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = false; s.AreDevToolsEnabled = false; s.IsPasswordAutosaveEnabled = false; s.IsGeneralAutofillEnabled = false;
        wv.CoreWebView2.WebMessageReceived += OnMessage;
        wv.CoreWebView2.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith("data:") && e.Uri != "about:blank") e.Cancel = true; };
        wv.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;
        wv.NavigateToString(Html());
    }

    void OnMessage(object s, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            switch (root.GetProperty("t").GetString())
            {
                case "ready":
                    cols = root.GetProperty("c").GetInt32(); rows = root.GetProperty("r").GetInt32();
                    if (!ready) { ready = true; LaunchPty(); }
                    break;
                case "in": pty?.Write(root.GetProperty("d").GetString()); break;
                case "size":
                    cols = root.GetProperty("c").GetInt32(); rows = root.GetProperty("r").GetInt32();
                    pty?.Resize(cols, rows); break;
                case "copy": { var t = root.GetProperty("v").GetString(); if (!string.IsNullOrEmpty(t)) try { Clipboard.SetText(t); } catch { } break; }
                case "paste": { try { if (Clipboard.ContainsText()) Post(new { cmd = "paste", v = Clipboard.GetText() }); } catch { } break; }
                case "drop":
                    var paths = new List<string>();
                    foreach (var o in e.AdditionalObjects) if (o is CoreWebView2File f) paths.Add(f.Path);
                    if (paths.Count > 0) FilesDropped?.Invoke(string.Join("\n", paths));
                    break;
            }
        }
        catch { }
    }

    void LaunchPty()
    {
        pty = new PtySession();
        pty.Output += b => queue.Enqueue(b);
        pty.Exited += code => Dispatcher.BeginInvoke(() => { Flush(); ProcessExited?.Invoke(code); });
        try
        {
            pty.Start(commandLine, workDir, env, (short)cols, (short)rows);
            flush.Start();
        }
        catch (Exception ex)
        {
            Post(Convert.ToBase64String(Encoding.UTF8.GetBytes("\r\n\x1b[31mStart fehlgeschlagen: " + ex.Message + "\x1b[0m\r\n")));
            ProcessExited?.Invoke(-1);
        }
    }

    void Flush()
    {
        if (queue.IsEmpty || wv.CoreWebView2 == null) return;
        using var ms = new MemoryStream();
        while (queue.TryDequeue(out var b)) ms.Write(b, 0, b.Length);
        Post(Convert.ToBase64String(ms.ToArray()));
    }

    void Post(object msg)
    {
        try
        {
            if (msg is string s) wv.CoreWebView2.PostWebMessageAsString(s);
            else wv.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(msg));
        }
        catch { }
    }

    // ---- Steuerung von außen
    public void Send(string text) => pty?.Write(text);

    /// <summary>Text eintippen und danach Enter drücken (getrennt, damit die CLI es als Eingabe und nicht als Einfügen sieht).</summary>
    public async void SendCommand(string text)
    {
        pty?.Write("\u0015" + text);
        await Task.Delay(140);
        pty?.Write("\r");
    }

    public void SetFont(int delta)
    {
        fontSize = Math.Clamp(fontSize + delta, 10, 28);
        Post(new { cmd = "font", v = fontSize });
    }

    public void FocusTerminal() { Post(new { cmd = "focus" }); wv.Focus(); }
    public void Refit() => Post(new { cmd = "fit" });

    /// <summary>Setzt die Schriftgröße absolut (Einstellungen).</summary>
    public void SetFontSize(int px)
    {
        fontSize = Math.Clamp(px, 10, 28);
        Post(new { cmd = "font", v = fontSize });
    }

    public void Close()
    {
        flush.Stop();
        try { pty?.Dispose(); } catch { }
        try { wv.Dispose(); } catch { }
    }
}
