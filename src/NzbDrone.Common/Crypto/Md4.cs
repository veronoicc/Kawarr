using System;
using System.Buffers.Binary;

namespace NzbDrone.Common.Crypto
{
    // MD4 (RFC 1320). .NET has no MD4; ed2k file hashes need it.
    public sealed class Md4
    {
        private static readonly int[] Round3Order = { 0, 2, 1, 3 };

        private readonly uint[] _state = { 0x67452301, 0xefcdab89, 0x98badcfe, 0x10325476 };
        private readonly byte[] _block = new byte[64];
        private readonly uint[] _x = new uint[16];

        private int _blockLength;
        private long _totalLength;

        public static byte[] Hash(ReadOnlySpan<byte> data)
        {
            var md4 = new Md4();
            md4.Update(data);

            return md4.Finish();
        }

        public void Update(ReadOnlySpan<byte> data)
        {
            _totalLength += data.Length;

            while (!data.IsEmpty)
            {
                if (_blockLength == 0 && data.Length >= 64)
                {
                    Transform(data.Slice(0, 64));
                    data = data.Slice(64);
                    continue;
                }

                var take = Math.Min(64 - _blockLength, data.Length);
                data.Slice(0, take).CopyTo(_block.AsSpan(_blockLength));
                _blockLength += take;
                data = data.Slice(take);

                if (_blockLength == 64)
                {
                    Transform(_block);
                    _blockLength = 0;
                }
            }
        }

        // Finishes the hash; the instance must not be used afterwards.
        public byte[] Finish()
        {
            var bitLength = _totalLength * 8;
            var padLength = _blockLength < 56 ? 56 - _blockLength : 120 - _blockLength;
            var padding = new byte[padLength + 8];

            padding[0] = 0x80;
            BinaryPrimitives.WriteInt64LittleEndian(padding.AsSpan(padLength), bitLength);
            Update(padding);

            var digest = new byte[16];

            for (var i = 0; i < 4; i++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(i * 4), _state[i]);
            }

            return digest;
        }

        private static uint Rol(uint v, int s) => (v << s) | (v >> (32 - s));

        private void Transform(ReadOnlySpan<byte> block)
        {
            for (var i = 0; i < 16; i++)
            {
                _x[i] = BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(i * 4));
            }

            var a = _state[0];
            var b = _state[1];
            var c = _state[2];
            var d = _state[3];

            // Round 1: F = (x & y) | (~x & z)
            for (var i = 0; i < 16; i += 4)
            {
                a = Rol(a + ((b & c) | (~b & d)) + _x[i], 3);
                d = Rol(d + ((a & b) | (~a & c)) + _x[i + 1], 7);
                c = Rol(c + ((d & a) | (~d & b)) + _x[i + 2], 11);
                b = Rol(b + ((c & d) | (~c & a)) + _x[i + 3], 19);
            }

            // Round 2: G = majority, constant 0x5a827999
            for (var i = 0; i < 4; i++)
            {
                a = Rol(a + ((b & c) | (b & d) | (c & d)) + _x[i] + 0x5a827999, 3);
                d = Rol(d + ((a & b) | (a & c) | (b & c)) + _x[i + 4] + 0x5a827999, 5);
                c = Rol(c + ((d & a) | (d & b) | (a & b)) + _x[i + 8] + 0x5a827999, 9);
                b = Rol(b + ((c & d) | (c & a) | (d & a)) + _x[i + 12] + 0x5a827999, 13);
            }

            // Round 3: H = parity, constant 0x6ed9eba1
            foreach (var i in Round3Order)
            {
                a = Rol(a + (b ^ c ^ d) + _x[i] + 0x6ed9eba1, 3);
                d = Rol(d + (a ^ b ^ c) + _x[i + 8] + 0x6ed9eba1, 9);
                c = Rol(c + (d ^ a ^ b) + _x[i + 4] + 0x6ed9eba1, 11);
                b = Rol(b + (c ^ d ^ a) + _x[i + 12] + 0x6ed9eba1, 15);
            }

            _state[0] += a;
            _state[1] += b;
            _state[2] += c;
            _state[3] += d;
        }
    }
}
