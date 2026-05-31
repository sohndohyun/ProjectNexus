using System.Diagnostics;

namespace NexusNetwork
{
    public class Packet
    {
        public Packet(Int32 length)
        { 
            _length = length;
            _payload = new byte[_length];
        }

        public Packet(byte[] payload)
        {
            _length = payload.Length;
            _payload = payload;
        }

        internal byte[] GetHeader()
        { 
            var header = new byte[HEADER_SIZE];
            header[0] = (byte)((_length >> 24) & 0xFF);
            header[1] = (byte)((_length >> 16) & 0xFF);
            header[2] = (byte)((_length >> 8) & 0xFF);
            header[3] = (byte)(_length & 0xFF);
            return header;
        }

        public readonly Int32 _length;
        public byte[] _payload;

        internal const int HEADER_SIZE = 4;
        internal const int MAX_PACKET_SIZE = 2048;
    }

    internal class PacketFactory
    {
        public PacketFactory()
        {
            _headCachedBuffer = new byte[Packet.HEADER_SIZE];
            _headCachedIndex = 0;
            _cachedPacket = null;
            _cachedIndex = 0;
        }

        public int Parse(byte[] payload, int offset, int length, out Packet? packet)
        {
            // 다 읽어도 헤더가 완성이 안되면!
            if (_headCachedIndex + length <= Packet.HEADER_SIZE)
            {
                Buffer.BlockCopy(payload, offset, _headCachedBuffer, _headCachedIndex, length);
                packet = null;
                return length;
            }

            var writeHeadSize = 0;

            // 해더부터 완성하자
            if (_headCachedIndex < Packet.HEADER_SIZE)
            {
                writeHeadSize = Packet.HEADER_SIZE - _headCachedIndex;
                Buffer.BlockCopy(payload, offset, _headCachedBuffer, _headCachedIndex, writeHeadSize);
                offset += writeHeadSize;
                _headCachedIndex += writeHeadSize;
                length -= writeHeadSize;


                Int32 payloadLength = (_headCachedBuffer[0] << 24) | (_headCachedBuffer[1] << 16)
                                    | (_headCachedBuffer[2] << 8)  | (_headCachedBuffer[3]);

                if (payloadLength > Packet.MAX_PACKET_SIZE)
                {
                    packet = null;
                    _headCachedIndex = 0;
                    return 0;
                }

                _cachedPacket = new(payloadLength);
            }

            // 여기에서는 _cachedPacket이 이미 할당되어 있어야함
            Debug.Assert(_cachedPacket != null);

            // 패킷 완성이 안될 경우
            if (_cachedIndex + length < _cachedPacket._length)
            {
                Buffer.BlockCopy(payload, offset, _cachedPacket._payload, _cachedIndex, length);
                _cachedIndex += length;
                packet = null;
                return writeHeadSize + length;
            }

            // 완성 가능
            var writeBodySize = _cachedPacket._length - _cachedIndex;
            Buffer.BlockCopy(payload, offset, _cachedPacket._payload, _cachedIndex, writeBodySize);

            // 리턴 패킷 설정
            packet = _cachedPacket;

            // 캐싱 지우기
            _headCachedIndex = 0;
            _cachedIndex = 0;
            _cachedPacket = null;

            return writeHeadSize + writeBodySize;
        }

        public void Clear()
        {
            _headCachedIndex = 0;
            _cachedPacket = null;
            _cachedIndex = 0;
        }

        readonly byte[] _headCachedBuffer;
        int _headCachedIndex;
        Packet? _cachedPacket;
        int _cachedIndex;
    }
}
