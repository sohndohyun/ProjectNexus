using Nito.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;

namespace NexusNetwork
{
    internal class Session
    {
        enum NetworkState 
        { 
            /// <summary>
            /// 연결 되어있지 않은 상태.
            /// 다른 클라이언트가 accept되면 이 disconnect된 session을 활용
            /// </summary>
            disconnected, 

            /// <summary>
            /// 연결된 상태
            /// </summary>
            connected, 

            /// <summary>
            /// 연결 종료 대기 상태
            /// </summary>
            pending_disconnected,

            /// <summary>
            /// process_disconnect 함수 전용 상태
            /// </summary>
            disconnect_process 
        }

        #region public
        public Session(Server server, UInt16 index, int bufferSize)
        {
            _server = server;
            _index = index;

            _recvArgs = new();
            _recvArgs.SetBuffer(new byte[bufferSize], 0, bufferSize);
            _recvArgs.Completed += ReceiveEventArg_Completed;

            _packetFactory = new();

            // send data
            _sendArgs = new();
            _sendArgs.Completed += SendEventArg_Completed;

            _sendBuffers = new();
            _sendPackets = new();
            _isSendProcessRunning = false;

            // disconnect data;
            _NetworkState = NetworkState.disconnected;
        }

        public bool Start(Socket socket, UInt64 counter, [NotNullWhen(true)] out UInt64? identifier)
        {
            if (Interlocked.CompareExchange(ref _NetworkState, NetworkState.connected, NetworkState.disconnected) == NetworkState.disconnected)
            {
                _identifier = (counter << 16) + _index;
                _socket = socket;
                StartReceive(_recvArgs);
                identifier = _identifier;
                return true;
            }
            identifier = null;
            return false;
        }

        public void SendPacket(Packet packet)
        {
            if (_NetworkState == NetworkState.connected && _socket != null && _socket.Connected)
            {
                _sendPackets.Enqueue(packet.GetHeader());
                _sendPackets.Enqueue(packet._payload);

                // Send Process는 세션당 하나만 실행중이어야해!
                if (Interlocked.CompareExchange(ref _isSendProcessRunning, true, false) == false)
                {
                    StartSend(_sendArgs);
                }
            }
        }

        public void Disconnect()
        {
            if (Interlocked.CompareExchange(ref _NetworkState, NetworkState.pending_disconnected, NetworkState.connected) == NetworkState.connected)
            {
                // if not sending, will disconnect right away
                if (_isSendProcessRunning == false)
                {
                    if (_socket != null && _socket.Connected)
                    {
                        SocketAsyncEventArgs saea = new();
                        saea.Completed += DisconnectEventArg_Completed;
                        if (!_socket.DisconnectAsync(saea))
                        {
                            saea.Dispose();
                            ProcessDisconnect(NetworkState.pending_disconnected);
                        }
                    }
                }
                else
                {
                    Console.WriteLine("start pending to disconnect until send process end");
                }
            }
        }

        #endregion

        #region private

        #region receive
        private void StartReceive(SocketAsyncEventArgs e)
        {
            if (_NetworkState == NetworkState.connected && _socket != null && _socket.Connected)
            {
                if (!_socket!.ReceiveAsync(e))
                {
                    ProcessReceive(e);
                }
            }
        }

        private void ReceiveEventArg_Completed(object? _, SocketAsyncEventArgs e) => ProcessReceive(e);

        private void ProcessReceive(SocketAsyncEventArgs e)
        {
            if (e.BytesTransferred > 0 && e.SocketError == SocketError.Success)
            {
                var byteTransferred = e.BytesTransferred;
                var offset = 0;
                do
                {
                    var writeLength = _packetFactory.Parse(e.Buffer!, offset, byteTransferred, out var packet);
                    if (packet != null)
                    {
                        _server.PushReceivedPacket(_identifier.GetValueOrDefault(0), packet);
                    }

                    if (writeLength == 0)
                    {
                        ProcessDisconnect(NetworkState.connected);
                        return;
                    }

                    offset += writeLength;
                    byteTransferred -= writeLength;

                } while (byteTransferred > 0);

                if (_NetworkState == NetworkState.connected)
                {
                    StartReceive(e);
                }
            }
            else
            {
                ProcessDisconnect(NetworkState.connected);
            }
        }
        #endregion

        #region send

        private void StartSend(SocketAsyncEventArgs e)
        {
            while (_sendPackets.TryDequeue(out var buffer))
            {
                _sendBuffers.AddToBack(buffer);
            }

            if (_sendBuffers.Count > 0)
            {
                e.BufferList = _sendBuffers;

                if (!_socket!.SendAsync(e))
                {
                    ProcessAfterSend(e);
                }
            }
        }

        private void SendEventArg_Completed(object? _, SocketAsyncEventArgs e) => ProcessAfterSend(e);

        private void ProcessAfterSend(SocketAsyncEventArgs e)
        {
            if (e.BytesTransferred <= 0 || e.SocketError != SocketError.Success)
            {
                ProcessDisconnect(NetworkState.connected);
                return;
            }

            var byteSended = e.BytesTransferred;
            do
            {
                var frontBuf = _sendBuffers.RemoveFromFront();
                if (byteSended >= frontBuf.Count)
                {
                    byteSended -= frontBuf.Count;
                }
                else if (frontBuf.Array is not null)
                {
                    ArraySegment<byte> newfrontBuf = new(frontBuf.Array, byteSended, frontBuf.Count - byteSended);
                    byteSended = 0;
                    _sendBuffers.AddToFront(newfrontBuf);
                }

            } while (byteSended > 0);

            e.BufferList = null;

            if (_sendBuffers.Count > 0)
            {
                StartSend(e);
            }
            else
            {
                _ = Interlocked.Exchange(ref _isSendProcessRunning, false);
                if (_NetworkState == NetworkState.pending_disconnected)
                {
                    ProcessDisconnect(NetworkState.pending_disconnected);
                }
            }
        }

        #endregion

        #region disconnect

        private void DisconnectEventArg_Completed(object? sender, SocketAsyncEventArgs e) 
        {
            e.Dispose();
            ProcessDisconnect(NetworkState.pending_disconnected); 
        }
        
        // Disconnect 핵심 로직
        // socket에러, 연결 끊기는 경우 connected로 옴
        private void ProcessDisconnect(NetworkState compareNetworkState)
        {
            if (Interlocked.CompareExchange(ref _NetworkState, NetworkState.disconnect_process, compareNetworkState) == compareNetworkState)
            {
                if (_socket != null)
                {
                    try
                    {
                        _socket.Shutdown(SocketShutdown.Both);
                    }
                    catch (Exception ex)
                    {
                        // 소켓 닫기 오류 처리 (예: 로깅)
                        Console.WriteLine($"소켓 닫기 오류: {ex.Message}");
                    }

                    _socket.Close();
                    _socket = null;
                }

                _packetFactory.Clear();
                _sendPackets.Clear();
                _sendBuffers.Clear();

                _server.PushDisconnectedId(_identifier!.Value);
                _identifier = null;

                _ = Interlocked.Exchange(ref _isSendProcessRunning, false);
                _ = Interlocked.Exchange(ref _NetworkState, NetworkState.disconnected);

            }

        }
        #endregion

        #endregion


        #region members

        private Socket? _socket;
        private readonly UInt16 _index;
        private UInt64? _identifier;
        internal UInt64 Identifier { get { return _identifier.GetValueOrDefault(0); } }

        // member for receive
        private readonly PacketFactory _packetFactory;
        private readonly SocketAsyncEventArgs _recvArgs;

        // member for send
        // 전송중인지 flag
        private bool _isSendProcessRunning;
        private readonly SocketAsyncEventArgs _sendArgs;
        // 전송하기 위해 대기타는 놈들
        private readonly ConcurrentQueue<byte[]> _sendPackets;
        // 전송 중인 놈들
        private readonly Deque<ArraySegment<byte>> _sendBuffers;

        // member for disconnect
        private NetworkState _NetworkState;

        private readonly Server _server;

        #endregion
    }
}
