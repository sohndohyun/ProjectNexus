using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;

namespace NexusNetwork
{
    public class Client
    {
        public async Task ConnectAsync(string ip, int port)
        {
            try
            {
                _sock = new TcpClient();
                await _sock.ConnectAsync(ip, port);
                _stream = _sock.GetStream();
                IsConnected = true;
                _ = _stream.BeginRead(recvBuffer, receiveBeginIdx, recvBuffer.Length, new AsyncCallback(ReceiveCallback), null);
            }
            catch (Exception e)
            {
                Console.WriteLine($"서버 연결 실패: {e.Message}");
            }
        }

        public void Connect(string ip, int port)
        {
            try
            {
                _sock = new TcpClient();
                _sock.Connect(ip, port);
                _stream = _sock.GetStream();
                IsConnected = true;
                _ = _stream.BeginRead(recvBuffer, receiveBeginIdx, recvBuffer.Length, new AsyncCallback(ReceiveCallback), null);
            }
            catch (Exception e)
            {
                Console.WriteLine($"서버 연결 실패: {e.Message}");
            }
        }

        public void Send(UInt16 packetType, byte[] payload)
        {
            if (!IsConnected || _stream == null) return;

            var payloadLength = (UInt16)payload.Length;

            // BitConverter쓰지말것... LittleEndian임...
            sendBuffer[0] = (byte)(payloadLength >> 8);  // 상위 바이트
            sendBuffer[1] = (byte)(payloadLength & 0xFF); // 하위 바이트
            sendBuffer[2] = (byte)(packetType >> 8);  // 상위 바이트
            sendBuffer[3] = (byte)(packetType & 0xFF); // 하위 바이트

            Buffer.BlockCopy(payload, 0, sendBuffer, 4, payload.Length);

            try
            {
                _stream.Write(sendBuffer, 0, payload.Length + 4);
            }
            catch (Exception e)
            {
                Console.WriteLine($"전송 오류: {e.Message}");
            }
        }

        private void ReceiveCallback(IAsyncResult ar)
        {
            try
            {
                var bytesRead = _stream?.EndRead(ar) ?? 0;
                if (bytesRead == 0)
                {
                    _stream?.Close();
                    _stream = null;
                    _sock?.Close();
                    _sock = null;
                    IsConnected = false;
                    return;
                }

                var dataSize = receiveBeginIdx + bytesRead;
                while (true)
                {
                    // 해더도 못받았다면?
                    if (dataSize < 4)
                    {
                        receiveBeginIdx = dataSize;
                        _ = _stream?.BeginRead(recvBuffer, receiveBeginIdx, recvBuffer.Length - receiveBeginIdx, new AsyncCallback(ReceiveCallback), null);
                        return;
                    }

                    var payloadLength = (UInt16)((recvBuffer[0] << 8) | recvBuffer[1]);
                    var packetSize = payloadLength + 4;

                    // 패킷을 다 못받았다면?
                    if (dataSize < packetSize)
                    {
                        receiveBeginIdx = dataSize;
                        _ = _stream?.BeginRead(recvBuffer, receiveBeginIdx, recvBuffer.Length - receiveBeginIdx, new AsyncCallback(ReceiveCallback), null);
                        return;
                    }

                    var packetType = (UInt16)((recvBuffer[2] << 8) | recvBuffer[3]);
                    var payload = new byte[payloadLength];
                    Buffer.BlockCopy(recvBuffer, 4, payload, 0, payloadLength);

                    receivedDataQueue.Enqueue((packetType, payload));

                    // recv버퍼 비우기
                    Buffer.BlockCopy(recvBuffer, packetSize, recvBuffer, 0, recvBuffer.Length - packetSize);
                    dataSize -= packetSize;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"수신 오류: {ex.Message}");
            }
        }

        public bool TryGetReceivedData(out UInt16? packetType, [NotNullWhen(true)] out byte[]? payload)
        {
            if (receivedDataQueue.TryDequeue(out var data))
            {
                packetType = data.Item1;
                payload = data.Item2;
                return true;
            }

            packetType = null;
            payload = null;

            return false;
        }


        private TcpClient? _sock;
        private NetworkStream? _stream;
        public bool IsConnected { get; private set; }

        private readonly byte[] sendBuffer = new byte[1024];

        private readonly byte[] recvBuffer = new byte[1024];
        private int receiveBeginIdx = 0;

        private readonly ConcurrentQueue<(UInt16, byte[])> receivedDataQueue = new();
    }
}
