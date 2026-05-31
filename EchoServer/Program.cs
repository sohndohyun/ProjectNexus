using System.Net;

namespace EchoServer
{
    internal class Program
    {
        static void Main(string[] _)
        {
            var echoServer = new EchoServer(IPAddress.Any, 30000, 10000, 1024, 25); 
            var serverHandler = echoServer.Run();
            serverHandler.Wait();
        }
    }
}
