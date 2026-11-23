using System;
using System.IO;
using NzbDrone.Common.Crypto;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public static class Ed2kHasher
    {
        public const int ChunkSize = 9728000;

        public static string ComputeHex(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);

            return Convert.ToHexString(Compute(stream)).ToLowerInvariant();
        }

        // "Red" ed2k: one chunk (or less) -> MD4(data); otherwise MD4 of the concatenated chunk hashes,
        // without a trailing empty-chunk hash for exact multiples of the chunk size (what AniDB expects).
        public static byte[] Compute(Stream stream)
        {
            var buffer = new byte[81920];
            var chunkHashes = new MemoryStream();
            var chunk = new Md4();
            var inChunk = 0;
            int read;

            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                var offset = 0;

                while (offset < read)
                {
                    var take = Math.Min(read - offset, ChunkSize - inChunk);
                    chunk.Update(buffer.AsSpan(offset, take));
                    offset += take;
                    inChunk += take;

                    if (inChunk == ChunkSize)
                    {
                        chunkHashes.Write(chunk.Finish());
                        chunk = new Md4();
                        inChunk = 0;
                    }
                }
            }

            // A trailing partial chunk (or an empty file) still gets hashed; an exact multiple does not.
            if (inChunk > 0 || chunkHashes.Length == 0)
            {
                chunkHashes.Write(chunk.Finish());
            }

            return chunkHashes.Length == 16 ? chunkHashes.ToArray() : Md4.Hash(chunkHashes.ToArray());
        }
    }
}
