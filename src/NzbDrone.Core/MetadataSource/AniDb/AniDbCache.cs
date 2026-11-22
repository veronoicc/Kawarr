using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public class AniDbCache : ModelBase
    {
        public int AniDbId { get; set; }

        // gzip-compressed UTF-8 XML
        public byte[] Xml { get; set; }

        public DateTime FetchedAt { get; set; }

        public static AniDbCache Create(int aniDbId, string xml, DateTime fetchedAt)
        {
            using var output = new MemoryStream();

            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true))
            {
                var bytes = Encoding.UTF8.GetBytes(xml);
                gzip.Write(bytes, 0, bytes.Length);
            }

            return new AniDbCache { AniDbId = aniDbId, Xml = output.ToArray(), FetchedAt = fetchedAt };
        }

        public string GetXml()
        {
            using var input = new MemoryStream(Xml);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);

            return reader.ReadToEnd();
        }
    }
}
