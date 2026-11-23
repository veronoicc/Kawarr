using System;
using System.IO;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Crypto;
using NzbDrone.Core.MetadataSource.AniDb;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class Ed2kHasherFixture
    {
        private const int Chunk = 9728000;

        private string _path;

        [SetUp]
        public void Setup()
        {
            _path = Path.GetTempFileName();
        }

        [TearDown]
        public void TearDown()
        {
            File.Delete(_path);
        }

        private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

        private string HashOfZeros(int length)
        {
            File.WriteAllBytes(_path, new byte[length]);

            return Ed2kHasher.ComputeHex(_path);
        }

        [Test]
        public void should_hash_empty_file_as_md4_of_nothing()
        {
            HashOfZeros(0).Should().Be("31d6cfe0d16ae931b73c59d7e0c089c0");
        }

        [Test]
        public void should_use_plain_md4_for_exactly_one_chunk()
        {
            HashOfZeros(Chunk).Should().Be(Hex(Md4.Hash(new byte[Chunk])));
        }

        [Test]
        public void should_hash_chunk_hashes_for_one_chunk_plus_one_byte()
        {
            var expected = Md4.Hash(Md4.Hash(new byte[Chunk]).Concat(Md4.Hash(new byte[1])).ToArray());

            HashOfZeros(Chunk + 1).Should().Be(Hex(expected));
        }

        [Test]
        public void should_not_append_empty_chunk_for_exact_multiples()
        {
            var chunkHash = Md4.Hash(new byte[Chunk]);
            var expected = Md4.Hash(chunkHash.Concat(chunkHash).ToArray());

            HashOfZeros(Chunk * 2).Should().Be(Hex(expected));
        }
    }
}
