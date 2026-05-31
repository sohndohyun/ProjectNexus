using NexusNetwork;
using System.Diagnostics;
using System.Net;
using System.Text;

namespace EchoServer
{
    internal class EchoServer
    {
        public EchoServer(IPAddress ipAddress, int port, int maxConnection, int bufferSize, int targetFps)
        {
            _server = new(new IPEndPoint(ipAddress, port), maxConnection, bufferSize);
            _targetFrameTimeMs = 1000.0 / targetFps;
        }

        public async Task Run()
        {
            _server.Start();

            Console.WriteLine($"Server Begin");

            var sw = Stopwatch.StartNew();

            while (true)
            {
                if (_server.AcceptedId(out var acceptId))
                {
                    Console.WriteLine($"ID: {acceptId} connected");
                }

                if (_server.ReceivedPacket(out var recvId, out var packet))
                {
                    var str = Encoding.UTF8.GetString(packet._payload);
                    Console.WriteLine($"[ID: {recvId}] received packet \"{str}\"");

                    if (!_server.SendPacket(recvId, packet))
                    {
                        Console.WriteLine($"[ID: {recvId}] not found!");
                    }
                }

                if (_server.DisconnectedId(out var disconnectedId))
                {
                    Console.WriteLine($"[ID: {disconnectedId}] disconnected");
                }

                var elapsedTime = sw.Elapsed.TotalMilliseconds;
                if (elapsedTime > _targetFrameTimeMs)
                {
                    await Task.Delay(1); // cpu절약을 위해 프레임드랍의 경우에도 쉬어주자.
                }
                else
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(_targetFrameTimeMs - elapsedTime));
                }

                sw.Restart();
            }
        }

        private Server _server;
        double _targetFrameTimeMs;
    }
}
