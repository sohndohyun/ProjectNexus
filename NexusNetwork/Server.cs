using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace NexusNetwork
{
    public class Server
    {
        /// <summary>
        /// Server의 생성자입니다.
        /// </summary>
        /// <param name="endPoint"> 서버의 ip와 port </param>
        /// <param name="maxConnection"> 최대 connection </param>
        /// <param name="bufferSize"> session의 수신 버퍼 크기 </param>
        public Server(IPEndPoint endPoint, int maxConnection, int bufferSize) 
        {
            _ipEndPoint = endPoint;
            _maxConnection = maxConnection;
            _bufferSize = bufferSize;

            _userCounter = 0;
            _listener = new(endPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            _receivedPackets = new();
            _acceptedIds = new();
            _disconnectedIds = new();

            _sessions = new Session[maxConnection];
            for (UInt16 i = 0; i < _maxConnection; ++i)
            {
                _sessions[i] = new(this, i, _bufferSize);
            }
        }

        /// <summary>
        /// Bind, Listen 진행 후 Accept 로직 시작.
        /// </summary>
        public void Start()
        {
            _listener.Bind(_ipEndPoint);
            _listener.Listen(1000);

            var acceptEventArg = new SocketAsyncEventArgs();
            acceptEventArg.Completed += AcceptEventArg_Completed;
            StartAccept(acceptEventArg);
        }

        private void StartAccept(SocketAsyncEventArgs e)
        {
            try
            {
                if (!_listener.AcceptAsync(e))
                {
                    // iocp로 넘김없이 바로 끝나는 경우는 직접 Complete처리 해줘야함
                    ProcessAccept(e);
                }
                // 여기로 나오면 iocp에서 대기중
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        private void AcceptEventArg_Completed(object? _, SocketAsyncEventArgs e) => ProcessAccept(e);

        private void ProcessAccept(SocketAsyncEventArgs e)
        {
            if (e.SocketError == SocketError.Success && e.AcceptSocket != null)
            {
                var sessionSocket = e.AcceptSocket;
                _userCounter++;

                foreach (var session in _sessions)
                {
                    if (session!.Start(sessionSocket, _userCounter, out var identifier))
                    {
                        _acceptedIds.Enqueue(identifier.Value);
                        break;
                    }
                }
            }
            else
            {
                Console.WriteLine($"Accept Failed: {e.SocketError}");
                e.AcceptSocket?.Close();
            }

            // Before calling the AcceptAsync method, set the AcceptSocket property to null. 
            // If this property is not null, the method throws an InvalidOperationException.
            e.AcceptSocket = null;
            StartAccept(e);
        }

        /// <summary>
        /// identifier에 맞는 session을 찾아 packet send를 시도
        /// </summary>
        /// <param name="identifier"> AcceptedIds에서 받은 id </param>
        /// <param name="packet">보낼 패킷</param>
        /// <returns> 적절한 identifier가 아닐경우 실패 </returns>
        public bool SendPacket(UInt64 identifier, Packet packet)
        {
            var session = GetSession(identifier);
            if (session != null)
            {
                session.SendPacket(packet);
                return true;
            }
            return false;
        }

        /// <summary>
        /// identifier에 맞는 session을 찾아 연결 종료 처리를 시도
        /// </summary>
        /// <param name="identifier"> AcceptedIds에서 받은 id </param>
        /// <returns> 적절한 identifier가 아닐경우 실패 </returns>
        public bool Disconnect(UInt64 identifier)
        {
            var session = GetSession(identifier);
            if (session != null)
            {
                session.Disconnect();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Accept된 Session의 identifier를 리턴합니다.
        /// </summary>
        /// <param name="identifier"> 리턴된 id값 </param>
        /// <returns> 없으면 false </returns>
        public bool AcceptedId(out UInt64 identifier) => _acceptedIds.TryDequeue(out identifier);

        internal void PushReceivedPacket(UInt64 identifier, Packet packet)
        {
            if (identifier == 0)
                return;

            _receivedPackets.Enqueue((identifier, packet));
        }

        /// <summary>
        /// Received된 Packet과 받은 Session의 id를 리턴합니다.
        /// </summary>
        /// <param name="identifier"> Session의 id </param>
        /// <param name="packet"> 받은 패킷 </param>
        /// <returns> 없으면 false </returns>
        public bool ReceivedPacket(out UInt64 identifier, [NotNullWhen(true)] out Packet? packet)
        {
            if (_receivedPackets.TryDequeue(out var result))
            {
                identifier = result.Item1;
                packet = result.Item2;
                return true;
            }
            identifier = 0;
            packet = null;
            return false;
        }

        internal void PushDisconnectedId(UInt64 identifier) => _disconnectedIds.Enqueue(identifier);

        /// <summary>
        /// Disconnect된 Session의 identifier를 리턴합니다.
        /// 연결이 끊겼거나, Disconnect함수를 호출하여 연결을 끊길 시 disconnectQueue에 쌓입니다.
        /// </summary>
        /// <param name="identifier"> Disconnect </param>
        /// <returns> 없으면 false </returns>
        public bool DisconnectedId(out UInt64 identifier) => _disconnectedIds.TryDequeue(out identifier);


        private Session? GetSession(UInt64 identifier)
        {
            var index = (UInt16)(identifier & 0xFFFF);
            if (_maxConnection <= index)
                return null;

            var session = _sessions[index];
            return session.Identifier == identifier ? session : null;
        }

        private readonly IPEndPoint _ipEndPoint;
        private readonly Socket _listener;
        private readonly int _maxConnection;
        private readonly int _bufferSize;
        private readonly Session[] _sessions;
        private UInt64 _userCounter;

        private readonly ConcurrentQueue<UInt64> _acceptedIds;

        private readonly ConcurrentQueue<(UInt64, Packet)> _receivedPackets;
        private readonly ConcurrentQueue<UInt64> _disconnectedIds;
    }
}
