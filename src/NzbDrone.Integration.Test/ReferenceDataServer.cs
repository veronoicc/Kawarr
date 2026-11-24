using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Web;

namespace NzbDrone.Integration.Test
{
    // Serves the reference datasets every instance downloads on start (and the per-anime AniDB API) from checked-in fixtures,
    // so the suite never fetches those from anidb.net or GitHub. Cover images still come from AniDB's CDN; failures there are only logged.
    public class ReferenceDataServer : IDisposable
    {
        private const string NotFoundXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><error>Anime not found</error>";

        private readonly HttpListener _listener = new HttpListener();
        private readonly string _root;
        private readonly string _baseUrl;
        private readonly ConcurrentQueue<string> _requests = new ConcurrentQueue<string>();

        public ReferenceDataServer(string root)
        {
            _root = root;

            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            _baseUrl = $"http://localhost:{port}";
            _listener.Prefixes.Add(_baseUrl + "/");
        }

        public IReadOnlyCollection<string> Requests => _requests;

        public Dictionary<string, string> EnvironmentVariables => new Dictionary<string, string>
        {
            ["Kawarr__ReferenceData__AniDbTitlesUrl"] = _baseUrl + "/anime-titles.xml.gz",
            ["Kawarr__ReferenceData__OfflineDatabaseUrl"] = _baseUrl + "/anime-offline-database.json",
            ["Kawarr__ReferenceData__FribbUrl"] = _baseUrl + "/anime-list-full.json",
            ["Kawarr__ReferenceData__AnimeListsUrl"] = _baseUrl + "/anime-list-master.xml",
            ["Kawarr__ReferenceData__AniDbHttpApiUrl"] = _baseUrl + "/httpapi",
            ["Kawarr__ReferenceData__CommunityDataUrl"] = _baseUrl + "/community/"
        };

        public void Start()
        {
            _listener.Start();
            _ = Task.Run(Serve);
        }

        public void Dispose()
        {
            _listener.Close();
        }

        private async Task Serve()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;

                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception ex) when (ex is HttpListenerException || ex is ObjectDisposedException)
                {
                    return;
                }

                try
                {
                    Respond(context);
                }
                catch (Exception ex)
                {
                    // One broken request (client killed mid-download, bad query) must not stop the server for later fixtures
                    Console.WriteLine($"ReferenceDataServer: {context.Request.RawUrl} failed: {ex.Message}");
                }
            }
        }

        private void Respond(HttpListenerContext context)
        {
            var url = context.Request.Url;
            _requests.Enqueue(context.Request.RawUrl);

            try
            {
                var (status, body) = Resolve(url);

                context.Response.StatusCode = status;
                context.Response.OutputStream.Write(body, 0, body.Length);
            }
            finally
            {
                context.Response.Close();
            }
        }

        private (int Status, byte[] Body) Resolve(Uri url)
        {
            var path = url.AbsolutePath;

            if (path == "/anime-titles.xml.gz")
            {
                return (200, Gzip(File.ReadAllBytes(Path.Combine(_root, "anime-titles.xml"))));
            }

            if (path == "/httpapi")
            {
                var file = Path.Combine(_root, "anidb", int.Parse(HttpUtility.ParseQueryString(url.Query)["aid"]) + ".xml");

                // AniDB answers unknown aids with 200 and an <error> body.
                return (200, File.Exists(file) ? File.ReadAllBytes(file) : Encoding.UTF8.GetBytes(NotFoundXml));
            }

            var relative = path.TrimStart('/');

            if (relative.Length > 0 && !relative.Contains("..") && File.Exists(Path.Combine(_root, relative)))
            {
                return (200, File.ReadAllBytes(Path.Combine(_root, relative)));
            }

            return (404, Array.Empty<byte>());
        }

        private static byte[] Gzip(byte[] data)
        {
            using var output = new MemoryStream();

            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, true))
            {
                gzip.Write(data, 0, data.Length);
            }

            return output.ToArray();
        }
    }
}
