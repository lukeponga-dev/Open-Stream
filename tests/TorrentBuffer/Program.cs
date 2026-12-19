// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using MonoTorrent;
using MonoTorrent.Client;
using System.Net;
var root=Directory.CreateTempSubdirectory("peer-test-").FullName;
const int MiB = 1024*1024;
if (Open_Stream.Services.AdaptiveTorrentBuffer.ResumeTarget(120L*MiB,TimeSpan.FromSeconds(120),32*MiB)!=12*MiB ||
    Open_Stream.Services.AdaptiveTorrentBuffer.ResumeTarget(1200L*MiB,TimeSpan.FromSeconds(120),32*MiB)!=24*MiB ||
    Open_Stream.Services.AdaptiveTorrentBuffer.ResumeTarget(2L*MiB,TimeSpan.Zero,32*MiB)!=2*MiB ||
    Open_Stream.Services.AdaptiveTorrentBuffer.IsReady(MiB,4*MiB,false) ||
    !Open_Stream.Services.AdaptiveTorrentBuffer.IsReady(MiB,4*MiB,true))
    throw new Exception("Adaptive buffer policy failed");
Console.WriteLine("Adaptive buffering: bitrate, bounded target, short file, and EOF tests passed");
var file=Path.Combine(root,"sample.mp4");
var expected=new byte[10*1024*1024];
new Random(170).NextBytes(expected);
File.WriteAllBytes(file,expected);
var creator=new TorrentCreator();
var torrent=Torrent.Load(await creator.CreateAsync(new TorrentFileSource(file)));
using var engine=new ClientEngine(new EngineSettingsBuilder{
 CacheDirectory=Path.Combine(root,"cache"), AllowPortForwarding=false, AllowLocalPeerDiscovery=false,
 DhtEndPoint=null, ListenEndPoints=new Dictionary<string,IPEndPoint>(), DiskCacheBytes=0, MaximumOpenFiles=12,MaximumConnections=40
}.ToSettings());
using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(120));
var manager=await engine.AddStreamingAsync(torrent,root);
await manager.HashCheckAsync(false).WaitAsync(deadline.Token);
await manager.StartAsync();
await manager.WaitForMetadataAsync(deadline.Token);
Console.WriteLine($"Local verified {manager.Progress}%");
await using(var input=await Open_Stream.Services.TorrentReadAheadStream.OpenVideoAsync(await manager.StreamProvider!.CreateStreamAsync(manager.Files[0],false,deadline.Token),1024*1024,deadline.Token)){
await input.PrimeAsync(524288,deadline.Token);
Console.WriteLine($"Ready {input.Available}");
input.Seek(-65536, SeekOrigin.End);
var footer=new byte[65536];
await input.ReadExactlyAsync(footer,deadline.Token);
if(!expected.AsSpan(expected.Length-footer.Length).SequenceEqual(footer))throw new Exception("Footer mismatch");
input.Seek(0,SeekOrigin.Begin);
if(input.Available<524288)throw new Exception("Footer probe discarded startup bytes");
Console.WriteLine("Index probe preserved startup window");
var block=new byte[77881];
for(int i=0;i<80;i++){
 await input.ReadExactlyAsync(block,deadline.Token);
 if(!expected.AsSpan(i*block.Length,block.Length).SequenceEqual(block))throw new Exception("Ring mismatch");
}
Console.WriteLine("Sequential wraparound passed");
foreach(var offset in new[]{0,800000,12000,10000000,600000,expected.Length-4096}){
 input.Seek(offset,SeekOrigin.Begin);
 var data=new byte[4096];
 await input.ReadExactlyAsync(data,deadline.Token);
 if(!expected.AsSpan(offset,data.Length).SequenceEqual(data))throw new Exception("Mismatch");
 Console.WriteLine($"Verified 4096 bytes at {offset}");
}}
await engine.StopAllAsync(TimeSpan.FromSeconds(2));

// Verify startup on a real partial torrent without any peer or footer.
var partialRoot=Directory.CreateDirectory(Path.Combine(root,"partial")).FullName;
File.WriteAllBytes(Path.Combine(partialRoot,"sample.mp4"),expected[..1048576]);
using(var partialEngine=new ClientEngine(new EngineSettingsBuilder {
 CacheDirectory=Path.Combine(partialRoot,"cache"),AllowPortForwarding=false,AllowLocalPeerDiscovery=false,
 DhtEndPoint=null,ListenEndPoints=new Dictionary<string,IPEndPoint>(),DiskCacheBytes=0
}.ToSettings())){
 var partialManager=await partialEngine.AddStreamingAsync(torrent,partialRoot);
 await partialManager.HashCheckAsync(false).WaitAsync(deadline.Token);
 await partialManager.StartAsync();
 var selected=partialManager.Files[0];
 if(!partialManager.Bitfield[0] || partialManager.Bitfield[selected.EndPieceIndex]) throw new Exception("Expected partial torrent");
 var raw=await partialManager.StreamProvider!.CreateStreamAsync(selected,false,deadline.Token);
 await using(var stream=await Open_Stream.Services.TorrentReadAheadStream.OpenVideoAsync(raw,524288,deadline.Token,indexReady:false)){
  await stream.PrimeAsync(262144,deadline.Token);
  var prefix=new byte[262144];
  await stream.ReadExactlyAsync(prefix,deadline.Token);
  if(!expected.AsSpan(0,prefix.Length).SequenceEqual(prefix))throw new Exception("Partial file mismatch");
  Console.WriteLine($"Partial torrent {partialManager.Progress:F1}% verified without last piece");
 }
 Console.WriteLine($"Before stop {partialManager.State} {partialManager.Error?.Reason} {partialManager.Error?.Exception.Message}");
 await partialManager.StopAsync().WaitAsync(deadline.Token);
}
// Verify page storage with a real TorrentManager file and verify the strict cap.
var pageRoot=Path.Combine(root,"pieces");
using(var writer=new Open_Stream.Services.BoundedTorrentPieceWriter(pageRoot,2*1024*1024)){
 var selected=manager.Files[0];
 var input=expected.AsMemory(1024*1024-2000,4000);
 await writer.WriteAsync(selected,1024*1024-2000,input);
 var output=new byte[4000];
 if(await writer.ReadAsync(selected,1024*1024-2000,output)!=output.Length || !input.Span.SequenceEqual(output)) throw new Exception("Piece cache data mismatch");
 if(await writer.ReadAsync(selected,0,output)!=0) throw new Exception("Unwritten byte returned as data");
 try { await writer.WriteAsync(selected,2*1024*1024,input); throw new Exception("Expected capacity rejection"); }
 catch(IOException){ if(writer.ReservedBytes!=2*1024*1024) throw new Exception("Budget changed on rejection"); }
 if(Directory.EnumerateFiles(pageRoot).Sum(f=>new FileInfo(f).Length)>2*1024*1024) throw new Exception("Physical page size exceeds cap");
 Console.WriteLine("Bounded writer: cross-page read, gap detection, and capacity enforcement passed");
}
using(var writer=new Open_Stream.Services.BoundedTorrentPieceWriter(Path.Combine(root,"stream-pieces"), 16*1024*1024))
using(var customEngine=new ClientEngine(new EngineSettingsBuilder {CacheDirectory=Path.Combine(root,"custom-cache"),AllowPortForwarding=false,AllowLocalPeerDiscovery=false,DhtEndPoint=null,ListenEndPoints=new Dictionary<string,IPEndPoint>(),DiskCacheBytes=0}.ToSettings(),Factories.Default.WithPieceWriterCreator(_=>writer))){
 var customManager=await customEngine.AddStreamingAsync(torrent,Path.Combine(root,"custom-media"));
 var selected=customManager.Files[0];
 for(int i=0;i<expected.Length;i+=16384) await writer.WriteAsync(selected,i,expected.AsMemory(i,Math.Min(16384,expected.Length-i)));
 await customManager.HashCheckAsync(false).WaitAsync(deadline.Token);
 if(customManager.Progress!=100) throw new Exception("Custom writer hash check failed");
 await customManager.StartAsync();
 using(var stream=await customManager.StreamProvider!.CreateStreamAsync(selected,false,deadline.Token)){
  stream.Position=1024*1024-2000;
  var output=new byte[4000]; await stream.ReadExactlyAsync(output,deadline.Token);
  if(!expected.AsSpan(1024*1024-2000,4000).SequenceEqual(output)) throw new Exception("Custom writer streaming mismatch");
 }
 await customManager.StopAsync();
 Console.WriteLine("MonoTorrent verified and streamed data through bounded writer");
}
// Real loopback P2P transfer, not just reads of pre-seeded blocks.
using(var p2pDeadline=new CancellationTokenSource(TimeSpan.FromSeconds(45))){
 var listener=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0); listener.Start();
 int port=((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
 using var seederEngine=new ClientEngine(new EngineSettingsBuilder{CacheDirectory=Path.Combine(root,"seed-cache"),AllowPortForwarding=false,AllowLocalPeerDiscovery=false,DhtEndPoint=null,ListenEndPoints=new Dictionary<string,IPEndPoint>{{"ipv4",new IPEndPoint(IPAddress.Loopback,port)}},DiskCacheBytes=0}.ToSettings());
 var seeder=await seederEngine.AddAsync(torrent,root);
 await seeder.HashCheckAsync(false).WaitAsync(p2pDeadline.Token); await seeder.StartAsync();
 using var peerWriter=new Open_Stream.Services.BoundedTorrentPieceWriter(Path.Combine(root,"p2p-pages"),16*1024*1024);
 using var leecherEngine=new ClientEngine(new EngineSettingsBuilder{CacheDirectory=Path.Combine(root,"leecher-cache"),AllowPortForwarding=false,AllowLocalPeerDiscovery=false,DhtEndPoint=null,ListenEndPoints=new Dictionary<string,IPEndPoint>(),DiskCacheBytes=0}.ToSettings(),Factories.Default.WithPieceWriterCreator(_=>peerWriter));
 var leecher=await leecherEngine.AddStreamingAsync(torrent,Path.Combine(root,"p2p-media"));
 await leecher.ChangePickerAsync(new Open_Stream.Services.WindowPieceRequester(0,-1));
 await leecher.StartAsync();
 await leecher.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{port}")));
 while(leecher.OpenConnections==0) await Task.Delay(100,p2pDeadline.Token);
 if(peerWriter.ReservedBytes!=0 || leecher.Progress!=0) throw new Exception("Metadata-only picker downloaded payload");
 var firstWindow=new Open_Stream.Services.WindowedTorrentStream(leecher,leecher.Files[0],peerWriter,2*1024*1024, pinIndexes:true);
 await using(var stream=await Open_Stream.Services.TorrentReadAheadStream.OpenVideoAsync(firstWindow,1024*1024,p2pDeadline.Token,indexReady:false)){
  await stream.PrimeAsync(262144,p2pDeadline.Token);
  var received=new byte[262144]; await stream.ReadExactlyAsync(received,p2pDeadline.Token);
  if(!expected.AsSpan(0,received.Length).SequenceEqual(received)) throw new Exception("P2P byte mismatch");
  if(peerWriter.ReservedBytes==0) throw new Exception("No bounded cache writes");
  Console.WriteLine("Local P2P transfer through metadata-only to first-window transition passed");
  var footer=new byte[8192];
  stream.Position=expected.Length-footer.Length;
  await stream.ReadExactlyAsync(footer,p2pDeadline.Token);
  if(!expected.AsSpan(expected.Length-footer.Length).SequenceEqual(footer)) throw new Exception("Pinned footer mismatch");
  if(!leecher.Bitfield[0]) throw new Exception("Footer probe discarded verified header");
  stream.Position=0;
  await stream.ReadExactlyAsync(received,p2pDeadline.Token);
  if(!expected.AsSpan(0,received.Length).SequenceEqual(received)) throw new Exception("Header after footer mismatch");
  if(!leecher.Bitfield[leecher.Files[0].EndPieceIndex]) throw new Exception("Header probe discarded verified footer");
  Console.WriteLine("Real P2P decoder index seeks preserved verified header and footer");
 }
 await leecher.StopAsync();
 // Test the same bounded windows used by the Xbox player with a real P2P peer.
 using(var rolling=new Open_Stream.Services.WindowedTorrentStream(leecher,leecher.Files[0],peerWriter,2*1024*1024)){
  using var rollingDeadline=new CancellationTokenSource(TimeSpan.FromSeconds(90));
  var bytes=new byte[131072];
  var firstRead=rolling.ReadExactlyAsync(bytes,rollingDeadline.Token).AsTask();
  await Task.Delay(500,rollingDeadline.Token);
  await leecher.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{port}")));
  await firstRead;
  if(!expected.AsSpan(0,bytes.Length).SequenceEqual(bytes))throw new Exception("Window startup mismatch");
  foreach(int at in new[]{2048000,2200000,4200000,6500000,expected.Length-131072,0,3000000}){
   rolling.Position=at;
   await rolling.ReadExactlyAsync(bytes,rollingDeadline.Token);
   if(!expected.AsSpan(at,bytes.Length).SequenceEqual(bytes))throw new Exception($"Rolling seek mismatch at {at}");
   if(peerWriter.ReservedBytes>4*1024*1024)throw new Exception($"Rolling storage exceeded limit: {peerWriter.ReservedBytes}");
   Console.WriteLine($"Rolling window verified at {at}; reserved {peerWriter.ReservedBytes} bytes");
  }
 }
 await leecher.StopAsync(); await seeder.StopAsync();
}
Directory.Delete(root,true);
var faulty=new ShortReadSource(expected);
await using(var stream=await Open_Stream.Services.TorrentReadAheadStream.OpenVideoAsync(faulty,524288,deadline.Token)){
 await stream.PrimeAsync(262144,deadline.Token);
 var prefix=new byte[262144];
 await stream.ReadExactlyAsync(prefix,deadline.Token);
 if(faulty.Failures!=8 || !expected.AsSpan(0,prefix.Length).SequenceEqual(prefix))throw new Exception("Transient read recovery failed");
 Console.WriteLine("Recovered from a failed footer and seven short reads");
}

await using(var stream=new Open_Stream.Services.TorrentReadAheadStream(new FailedRegion(expected),524288)){
 await stream.PrimeAsync(131072,deadline.Token);
 while(stream.ReadError is null) await Task.Delay(30,deadline.Token);
 var data=new byte[65536];
 await stream.ReadExactlyAsync(data,deadline.Token);
 if(!expected.AsSpan(0,data.Length).SequenceEqual(data)) throw new Exception("Lost good bytes");
 stream.Seek(4096,SeekOrigin.End);
 if(await stream.ReadAsync(data,deadline.Token)!=0)throw new Exception("EOF probe failed");
 stream.Seek(1048576,SeekOrigin.Begin);
 await stream.ReadExactlyAsync(data,deadline.Token);
 if(!expected.AsSpan(1048576,data.Length).SequenceEqual(data))throw new Exception("Recovery mismatch");
 Console.WriteLine("Preserved buffered bytes, handled EOF probe and recovered after failed read-ahead");
}
var stalled = new StallOnce(expected);
await using(var buffered=new Open_Stream.Services.TorrentReadAheadStream(stalled,524288)){
 await stalled.Started.Task.WaitAsync(deadline.Token);
 using var cancel=new CancellationTokenSource(100);
 try { await buffered.PrimeAsync(100, cancel.Token); throw new Exception("Expected cancellation"); }
 catch(OperationCanceledException){Console.WriteLine("Cancelled stalled priming");}
 buffered.Position=250000;
 var data=new byte[4096];
 await buffered.ReadExactlyAsync(data,deadline.Token);
 if(!expected.AsSpan(250000,data.Length).SequenceEqual(data))throw new Exception("Stale bytes");
 Console.WriteLine("Seek while stalled passed");
}
var stuck=new StallOnce(expected);
var stopped=new Open_Stream.Services.TorrentReadAheadStream(stuck,524288);
await stuck.Started.Task.WaitAsync(deadline.Token);
await stopped.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
Console.WriteLine("Cancelled stalled playback");
sealed class FailedRegion(byte[] bytes):MemoryStream(bytes){
 public override Task<int> ReadAsync(byte[] b,int offset,int count,CancellationToken token){
  if(Position==131072) throw new IOException("Simulated inaccessible region");
  return base.ReadAsync(b,offset,count,token);
 }
}
sealed class ShortReadSource(byte[] bytes):MemoryStream(bytes){
 public int Failures;
 public override Task<int> ReadAsync(byte[] b,int offset,int count,CancellationToken token){
  if(Failures<8){
   Failures++;
   throw new InvalidOperationException("Could not read the requested data from the torrent");
  }
  return base.ReadAsync(b,offset,count,token);
 }
 public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default){
  if(Position>0 && Failures==0){
   Failures++;
   throw new InvalidOperationException("Could not read the requested data from the torrent");
  }
  return base.ReadAsync(buffer,token);
 }
}
sealed class StallOnce(byte[] data):MemoryStream(data){
 public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
 public override async Task<int> ReadAsync(byte[] b,int index,int count,CancellationToken ct){
  if (Started.TrySetResult()) await Task.Delay(Timeout.Infinite,ct);
  return await base.ReadAsync(b,index,count,ct);
 }
}

