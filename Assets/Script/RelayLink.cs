using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

// Only small ordered room and turn messages travel through Relay.
// A line is one connection. CrawlerRoom decides which seat it belongs to.
internal sealed class RelayLink : IDisposable
{
    // More lines than seats, so a player can return before the old connection has timed out.
    public const int Lines = 12;
    const int QueueFull = -5;
    NetworkDriver driver;
    NetworkPipeline reliable;
    readonly NetworkConnection[] peers = new NetworkConnection[Lines];
    // The reliable pipeline holds few packets at a time. The rest of a long replay waits here.
    readonly Queue<int[]>[] outbox = new Queue<int[]>[Lines];
    bool host, closed;
    float deadline;
    public Action<int,int[]> Message;
    public Action Connected;
    public Action<int> Lost;
    public Action<string> Failed;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Tests only: a port on this computer instead of Relay.
    public static ushort Loopback;
#endif

    public async Task<string> Open(string code)
    {
        host = string.IsNullOrEmpty(code);
        for (int i=0;i<Lines;i++) outbox[i]=new Queue<int[]>();
        var settings = new NetworkSettings();
        settings.WithNetworkConfigParameters(disconnectTimeoutMS:15000);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Loopback>0)
        {
            Start(settings,NetworkEndpoint.LoopbackIpv4.WithPort(Loopback),false);
            return "LOCAL";
        }
#endif
        if (string.IsNullOrEmpty(Application.cloudProjectId))
            throw new InvalidOperationException("Link a Unity Cloud project in Project Settings > Services first.");
        if (UnityServices.State != ServicesInitializationState.Initialized)
            await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        if (closed) return null;
        RelayServerData relay;
        if (host)
        {
            var allocation = await RelayService.Instance.CreateAllocationAsync(Lines-1);
            code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            relay = AllocationUtils.ToRelayServerData(allocation,"wss");
        }
        else relay = AllocationUtils.ToRelayServerData(await RelayService.Instance.JoinAllocationAsync(code),"wss");
        if (closed) return null;
        settings.WithRelayParameters(ref relay);
        Start(settings,NetworkEndpoint.AnyIpv4,true);
        return code;
    }

    void Start(NetworkSettings settings,NetworkEndpoint endpoint,bool relayed)
    {
        try { driver = NetworkDriver.Create(new WebSocketNetworkInterface(),settings); }
        finally { settings.Dispose(); }
        reliable = driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));
        if (host)
        {
            if (driver.Bind(endpoint)!=0 || driver.Listen()!=0)
                throw new InvalidOperationException("Relay could not start the room.");
        }
        else
        {
            peers[0] = relayed ? driver.Connect() : driver.Connect(endpoint);
            deadline = Time.realtimeSinceStartup + 20;
        }
    }

    public void Send(int line,int[] data)
    {
        if (closed || line<0 || !peers[line].IsCreated) return;
        outbox[line].Enqueue(data);
        Flush(line);
    }

    // A broken connection reports itself through a Disconnect event, so only a full queue matters here.
    void Flush(int line)
    {
        while (outbox[line].Count>0 && driver.GetConnectionState(peers[line])==NetworkConnection.State.Connected)
        {
            if (driver.BeginSend(reliable,peers[line],out var writer)!=0) return;
            foreach (int value in outbox[line].Peek()) writer.WriteInt(value);
            if (driver.EndSend(writer)==QueueFull) return;
            outbox[line].Dequeue();
        }
    }

    public void Drop(int line)
    {
        if (closed || line<0 || !peers[line].IsCreated) return;
        Flush(line);
        // Let the last message leave before the connection closes.
        driver.ScheduleUpdate().Complete();
        driver.Disconnect(peers[line]);
        peers[line]=default;
        outbox[line].Clear();
    }

    public void Poll()
    {
        if (closed || !driver.IsCreated) return;
        driver.ScheduleUpdate().Complete();
        if (driver.GetRelayConnectionStatus()==RelayConnectionStatus.AllocationInvalid ||
            (deadline>0 && Time.realtimeSinceStartup>deadline))
        {
            Failed("Relay timed out. Create or join a new room.");
            return;
        }
        if (host)
        {
            NetworkConnection connection;
            while ((connection=driver.Accept()).IsCreated)
            {
                int line=1;
                while (line<Lines && peers[line].IsCreated) line++;
                if (line==Lines) { driver.Disconnect(connection); continue; }
                outbox[line].Clear();
                peers[line]=connection;
            }
        }
        for (int i=0;i<peers.Length;i++)
        {
            // A message can close this line or the whole link.
            for (int n=0;n<64 && !closed && peers[i].IsCreated;n++)
            {
                var type=driver.PopEventForConnection(peers[i],out var reader);
                if (type==NetworkEvent.Type.Empty) break;
                if (type==NetworkEvent.Type.Connect) { Connected?.Invoke(); continue; }
                if (type==NetworkEvent.Type.Disconnect)
                {
                    peers[i]=default;
                    outbox[i].Clear();
                    if (host) { Lost(i); break; }
                    Failed("The connection to the host was lost.");
                    return;
                }
                if (type!=NetworkEvent.Type.Data) continue;
                if (reader.Length<4 || reader.Length>256 || reader.Length%4!=0) continue;
                var packet=new int[reader.Length/4];
                for (int j=0;j<packet.Length;j++) packet[j]=reader.ReadInt();
                deadline=0;
                Message(i,packet);
            }
            if (closed) return;
            if (peers[i].IsCreated) Flush(i);
        }
    }

    public void Dispose()
    {
        if (closed) return;
        closed=true;
        if (driver.IsCreated) driver.Dispose();
    }
}
