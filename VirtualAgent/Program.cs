using System.Runtime.CompilerServices;
using System.Text;

namespace VirtualAgent
{
    internal class Program
    {
        static void Main(string[] args)
        {
            var client = new NexusNetwork.Client();
            client.Connect("127.0.0.1", 30000);

            var data = Console.ReadLine();
            if (data != null)
            {
                client.Send(0, Encoding.UTF8.GetBytes(data));
            }

            while (true)
            {
                if (client.TryGetReceivedData(out var packetType, out var payload))
                {
                    Console.WriteLine($"{Encoding.UTF8.GetString(payload)}");

                    data = Console.ReadLine();
                    if (data != null)
                    {
                        client.Send(0, Encoding.UTF8.GetBytes(data));
                    }
                }
                else {
                    Console.WriteLine("failed to read");
                }

                Thread.Sleep(1000);
            }

        }
    }

}
