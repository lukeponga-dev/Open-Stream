// SPDX-License-Identifier: GPL-3.0-only
using MonoTorrent;
using MonoTorrent.Client;
using System.Net;
using System.Text.Json;
using System.Collections.Concurrent;

const string origin = "http://127.0.0.1:7485";
var test = args.Contains("--self-test");
var root = test ? Directory.CreateTempSubdirectory().FullName :
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","OpenStream");
Directory.CreateDirectory(root);
// Keep synced manifest URLs separate from the local write controls.
var keyFile = Path.Combine(root,".catalog-key");
if (!File.Exists(keyFile)) File.WriteAllText(keyFile,Guid.NewGuid().ToString("N"));
var prefix = "/" + File.ReadAllText(keyFile).Trim();
var videos = new ConcurrentDictionary<string,Video>();
foreach (var path in Directory.GetFiles(root,"*.complete.json"))
    foreach (var v in JsonSerializer.Deserialize<Video[]>(File.ReadAllText(path))!)
        if (File.Exists(v.Path)) videos[v.Id]=v;

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
var app = builder.Build();
app.Urls.Add(origin);
var status = "Ready";
var busy = 0;
var stop = app.Lifetime.ApplicationStopping;
CancellationTokenSource? current = null;
app.Use(async (ctx,next)=>{
    if (ctx.Request.Host.Value!="127.0.0.1:7485") { ctx.Response.StatusCode=403; return; }
    ctx.Response.Headers.CacheControl="no-store";
    if (ctx.Request.Path.StartsWithSegments(prefix))
        ctx.Response.Headers.AccessControlAllowOrigin="*";
    else {
        ctx.Response.Headers.ContentSecurityPolicy="default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; frame-ancestors 'none'";
        if (ctx.Request.Method=="POST" && ctx.Request.Headers.Origin!=origin) {
            ctx.Response.StatusCode=403; return;
        }
    }
    await next();
});
app.MapGet("/",()=>Results.Content($$"""
<!doctype html><meta charset=utf-8><title>Open Stream downloads</title>
<style>body{margin:8vh auto;max-width:650px;background:#0e1828;color:white;font:18px/1.6 system-ui;padding:20px}input,button{padding:12px;border-radius:8px;border:0}button{background:#58e0ed;cursor:pointer}input{width:95%}code{overflow-wrap:anywhere;color:#58e0ed}</style>
<h1>Open Stream downloads</h1><p>{{Volatile.Read(ref status)}} · {{videos.Count}} saved videos</p>
<form method=post action=/download><input name=magnet required maxlength=8192 placeholder="Paste a trusted magnet link"><p>Downloads the entire torrent and shares pieces while active. Only use authorised content.</p><button>Download</button></form>
<form method=post action=/stop><button>Stop transfer</button> <button formmethod=get formaction=/>Refresh</button></form>
<p>Save folder<br><code>{{WebUtility.HtmlEncode(root)}}</code></p>
<p>Paste this private URL into Stremio Desktop’s add-on search<br><code>{{origin}}{{prefix}}/manifest.json</code></p>
""","text/html; charset=utf-8"));
app.MapPost("/stop",()=>{
    lock (videos) current?.Cancel();
    return Results.Redirect("/");
});
app.MapPost("/download",async (HttpRequest request)=>{
    var magnet=(await request.ReadFormAsync())["magnet"].ToString().Trim();
    if (magnet.Length>8192 || !MagnetLink.TryParse(magnet,out var link) || link.InfoHashes.V1 is null) return Results.BadRequest("Invalid magnet");
    if (Interlocked.Exchange(ref busy,1)!=0) return Results.Conflict("Transfer already running");
    lock(videos) current=CancellationTokenSource.CreateLinkedTokenSource(stop);
    status="Finding peers";
    _=Download(link,current.Token);
    return Results.Redirect("/");
});
var addon=app.MapGroup(prefix);
addon.MapGet("/manifest.json",()=>new {id="org.openstream.localdownloads",version="1.0.0",name="Open Stream Downloads",
    resources=new[]{"catalog","meta","stream"},types=new[]{"movie"},idPrefixes=new[]{"osdl:"},
    catalogs=new[]{new {type="movie",id="saved",name="Saved on this PC"}}});
addon.MapGet("/catalog/movie/saved.json",()=>new {metas=videos.Values.Select(v=>v.Meta)});
addon.MapGet("/meta/movie/{id}.json",(string id)=>videos.TryGetValue(id,out var v)?Results.Ok(new {meta=v.Meta}):Results.NotFound());
addon.MapGet("/stream/movie/{id}.json",(string id)=>new {streams=videos.Values.Where(v=>v.Id==id).Select(v=>new {url=$"{origin}{prefix}/file/{id}",name="Local file"})});
addon.MapMethods("/file/{id}",["GET","HEAD"],(string id)=>videos.TryGetValue(id,out var v)&&File.Exists(v.Path)
    ?Results.File(v.Path,v.Mime,enableRangeProcessing:true):Results.NotFound());

async Task Download(MagnetLink link,CancellationToken token,PeerInfo? peer=null)
{
    try {
        using var engine=new ClientEngine(new EngineSettingsBuilder {
            CacheDirectory=Path.Combine(root,".cache"),AllowPortForwarding=false,
            AllowLocalPeerDiscovery=false,DhtEndPoint=test?null:new IPEndPoint(IPAddress.Any,0),
            ListenEndPoints=new Dictionary<string,IPEndPoint>()
        }.ToSettings());
        var hash=link.InfoHashes.V1?.ToHex() ?? throw new InvalidDataException();
        var folder=Path.Combine(root,hash);
        var manager=await engine.AddAsync(link,folder);
        await manager.StartAsync();
        try {
            if(peer!=null) await manager.AddPeerAsync(peer);
            await manager.WaitForMetadataAsync(token);
            while(!manager.Complete) {
                if(manager.State==TorrentState.Error) throw new IOException();
                Volatile.Write(ref status,$"Downloading {manager.Progress:F1}%");
                await Task.Delay(500,token);
            }
        } finally { await manager.StopAsync(); }
        // Expose only verified video files after the disk writer closes.
        var saved=new List<Video>();
        foreach(var f in manager.Files) {
            var path=Path.GetFullPath(f.FullPath);
            var mime=Path.GetExtension(path).ToLowerInvariant() switch {
                ".mp4"=>"video/mp4",".mkv"=>"video/x-matroska",".webm"=>"video/webm",_=>null};
            if(mime!=null && path.StartsWith(folder+Path.DirectorySeparatorChar,StringComparison.Ordinal)
                && File.Exists(path)) saved.Add(new($"osdl:{hash}-{saved.Count}",path,mime));
        }
        var index=Path.Combine(root,hash+".complete.json");
        File.WriteAllText(index+".tmp",JsonSerializer.Serialize(saved));
        File.Move(index+".tmp",index,true);
        foreach(var v in saved) videos[v.Id]=v;
        status=$"Complete · {saved.Count} supported videos";
    } catch(OperationCanceledException) { status="Stopped · partial files retained"; }
    catch(Exception ex) { status="Download failed · "+ex.GetType().Name; if(test) throw; }
    finally {
        lock(videos) { current?.Dispose(); current=null; }
        Interlocked.Exchange(ref busy,0);
    }
}
Console.WriteLine("Open "+origin);
if(!test) await app.RunAsync();
else {
    // Generate a private loopback swarm and verify the actual HTTP media bytes.
    using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(45));
    var bytes=System.Security.Cryptography.RandomNumberGenerator.GetBytes(524288);
    var source=Path.Combine(root,"fixture.mp4");
    File.WriteAllBytes(source,bytes);
    var torrent=Torrent.Load(await new TorrentCreator().CreateAsync(new TorrentFileSource(source)));
    using var seed=new ClientEngine(new EngineSettingsBuilder {
        CacheDirectory=Path.Combine(root,"seed"),AllowPortForwarding=false,
        AllowLocalPeerDiscovery=false,DhtEndPoint=null,
        ListenEndPoints=new Dictionary<string,IPEndPoint>{{"ipv4",new IPEndPoint(IPAddress.Loopback,37485)}}
    }.ToSettings());
    var manager=await seed.AddAsync(torrent,root);
    await manager.HashCheckAsync(false);
    await manager.StartAsync();
    await app.StartAsync();
    await Download(MagnetLink.Parse("magnet:?xt=urn:btih:"+torrent.InfoHashes.V1!.ToHex()),deadline.Token,
        new PeerInfo(new Uri("ipv4://127.0.0.1:37485")));
    using var client=new HttpClient();
    var catalog=await client.GetStringAsync(origin+prefix+"/catalog/movie/saved.json");
    var id=videos.Keys.Single();
    if(!catalog.Contains(id)) throw new InvalidDataException();
    var streams=await client.GetFromJsonAsync<JsonElement>(origin+prefix+"/stream/movie/"+id+".json");
    var actual=await client.GetByteArrayAsync(streams.GetProperty("streams")[0].GetProperty("url").GetString());
    if(!bytes.SequenceEqual(actual)) throw new InvalidDataException();
    await app.StopAsync();
    await manager.StopAsync();
    Console.WriteLine("PASS peer download, catalogue and media");
}
record Video(string Id,string Path,string Mime) {
    [System.Text.Json.Serialization.JsonIgnore]
    public object Meta=>new {id=Id,type="movie",name=System.IO.Path.GetFileNameWithoutExtension(Path)};
}
