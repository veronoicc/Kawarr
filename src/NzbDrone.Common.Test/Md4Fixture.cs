using System;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Crypto;

namespace NzbDrone.Common.Test
{
    [TestFixture]
    public class Md4Fixture
    {
        [TestCase("", "31d6cfe0d16ae931b73c59d7e0c089c0")]
        [TestCase("a", "bde52cb31de33e46245e05fbdbd6fb24")]
        [TestCase("abc", "a448017aaf21d8525fc10ae87aa6729d")]
        [TestCase("message digest", "d9130a8164549fe818874806e1c7014b")]
        [TestCase("abcdefghijklmnopqrstuvwxyz", "d79e1c308aa5bbcdeea8ed63df412da9")]
        [TestCase("12345678901234567890123456789012345678901234567890123456789012345678901234567890", "e33b4ddc9c38f2199c3e7b164fcc0536")]
        public void should_match_rfc1320_vectors(string input, string expected)
        {
            Convert.ToHexString(Md4.Hash(Encoding.ASCII.GetBytes(input))).ToLowerInvariant().Should().Be(expected);
        }

        [Test]
        public void should_give_same_hash_when_updated_incrementally()
        {
            var data = new byte[1000];
            new Random(1).NextBytes(data);

            var md4 = new Md4();

            for (var i = 0; i < data.Length; i += 7)
            {
                md4.Update(data.AsSpan(i, Math.Min(7, data.Length - i)));
            }

            md4.Finish().Should().Equal(Md4.Hash(data));
        }
    }
}
