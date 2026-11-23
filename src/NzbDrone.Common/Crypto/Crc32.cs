using System.IO;

namespace NzbDrone.Common.Crypto
{
    // CRC-32 (IEEE 802.3, reflected polynomial 0xEDB88320): the checksum fansub groups put in release names.
    public static class Crc32
    {
        private static readonly uint[] Table = BuildTable();

        public static uint Compute(Stream stream)
        {
            var buffer = new byte[81920];
            var crc = 0xFFFFFFFFu;
            int read;

            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (var i = 0; i < read; i++)
                {
                    crc = Table[(crc ^ buffer[i]) & 0xFF] ^ (crc >> 8);
                }
            }

            return ~crc;
        }

        private static uint[] BuildTable()
        {
            var table = new uint[256];

            for (uint n = 0; n < 256; n++)
            {
                var c = n;

                for (var k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }

                table[n] = c;
            }

            return table;
        }
    }
}
