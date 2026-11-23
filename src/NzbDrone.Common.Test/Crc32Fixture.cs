using System.IO;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Crypto;

namespace NzbDrone.Common.Test
{
    [TestFixture]
    public class Crc32Fixture
    {
        [Test]
        public void should_match_the_check_value_for_123456789()
        {
            using var stream = new MemoryStream(Encoding.ASCII.GetBytes("123456789"));

            Crc32.Compute(stream).Should().Be(0xCBF43926u);
        }

        [Test]
        public void should_be_zero_for_empty_stream()
        {
            using var stream = new MemoryStream();

            Crc32.Compute(stream).Should().Be(0x00000000u);
        }

        [Test]
        public void should_read_streams_larger_than_the_buffer()
        {
            var data = new byte[200000];

            for (var i = 0; i < data.Length; i++)
            {
                data[i] = (byte)(i % 251);
            }

            using var whole = new MemoryStream(data);
            using var chunked = new ChunkedStream(data, 7);

            Crc32.Compute(chunked).Should().Be(Crc32.Compute(whole));
        }

        // Returns at most n bytes per read, like a network or slow disk stream.
        private class ChunkedStream : MemoryStream
        {
            private readonly int _max;

            public ChunkedStream(byte[] data, int max)
                : base(data)
            {
                _max = max;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                return base.Read(buffer, offset, count > _max ? _max : count);
            }
        }
    }
}
