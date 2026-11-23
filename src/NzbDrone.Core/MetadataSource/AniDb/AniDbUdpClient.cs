using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NLog;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public class AniDbFileInfo
    {
        public int Fid { get; set; }
        public int Aid { get; set; }
        public int Eid { get; set; }
        public int Gid { get; set; }
    }

    public interface IAniDbUdpTransport
    {
        // Sends one datagram to the AniDB UDP API and returns the reply.
        string Exchange(string request);
    }

    public class AniDbUdpTransport : IAniDbUdpTransport
    {
        private readonly IConfigService _configService;

        public AniDbUdpTransport(IConfigService configService)
        {
            _configService = configService;
        }

        public string Exchange(string request)
        {
            // Bound to the configured local port on every exchange so a NAT/firewall mapping stays stable.
            using var udp = new UdpClient(_configService.AniDbUdpPort);
            udp.Client.ReceiveTimeout = 15000;
            udp.Connect("api.anidb.net", 9000);

            var bytes = Encoding.UTF8.GetBytes(request);
            udp.Send(bytes, bytes.Length);

            try
            {
                IPEndPoint remote = null;

                return Encoding.UTF8.GetString(udp.Receive(ref remote));
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                throw new AniDbException("AniDB UDP API did not answer in time", ex);
            }
        }
    }

    public interface IAniDbUdpClient
    {
        // Null when AniDB does not know the file (320).
        AniDbFileInfo IdentifyFile(long size, string ed2k);
    }

    public class AniDbUdpClient : IAniDbUdpClient, IHandle<ApplicationShutdownRequested>
    {
        private const string ClientName = "kawarrudp";
        private const int ClientVersion = 1;

        private static readonly TimeSpan PacketInterval = TimeSpan.FromMilliseconds(4000);
        private static readonly TimeSpan BanDuration = TimeSpan.FromHours(24);

        private readonly object _lock = new object();
        private readonly IAniDbUdpTransport _transport;
        private readonly IConfigService _configService;
        private readonly IRateLimitService _rateLimitService;
        private readonly Logger _logger;

        private string _session;
        private DateTime _lastUsed;

        public AniDbUdpClient(IAniDbUdpTransport transport, IConfigService configService, IRateLimitService rateLimitService, Logger logger)
        {
            _transport = transport;
            _configService = configService;
            _rateLimitService = rateLimitService;
            _logger = logger;
        }

        // One ban state for both AniDB APIs on purpose: AniDB bans the client/IP across HTTP and UDP, so a ban from either backs off both.
        // Sessions are dropped (with LOGOUT) after 30 idle minutes; AniDB expires them at ~35.
        public TimeSpan SessionIdleLimit { get; set; } = TimeSpan.FromMinutes(30);

        public AniDbFileInfo IdentifyFile(long size, string ed2k)
        {
            if (string.IsNullOrWhiteSpace(_configService.AniDbUsername) || string.IsNullOrEmpty(_configService.AniDbPassword))
            {
                throw new AniDbNotConfiguredException();
            }

            lock (_lock)
            {
                // Checked inside the lock so callers queued behind a ban-causing request send nothing.
                var bannedUntil = _configService.AniDbBannedUntil;

                if (bannedUntil > DateTime.UtcNow)
                {
                    throw new AniDbBannedException(bannedUntil);
                }

                if (_session != null && DateTime.UtcNow - _lastUsed > SessionIdleLimit)
                {
                    Logout();
                }

                for (var attempt = 0; attempt < 2; attempt++)
                {
                    _session ??= Authenticate();

                    var (code, body) = Send($"FILE size={size}&ed2k={ed2k}&fmask=7000000000&amask=00000000&s={_session}");

                    switch (code)
                    {
                        case 220:
                            _lastUsed = DateTime.UtcNow;

                            return ParseFile(body);
                        case 320:
                            _lastUsed = DateTime.UtcNow;

                            return null;
                        case 501:
                        case 506:
                            _session = null;
                            continue;
                        default:
                            throw MapError(code, body);
                    }
                }

                throw new AniDbException("AniDB UDP session could not be established");
            }
        }

        public void Handle(ApplicationShutdownRequested message)
        {
            lock (_lock)
            {
                Logout();
            }
        }

        // Best effort; the session is dropped either way.
        private void Logout()
        {
            if (_session == null)
            {
                return;
            }

            var session = _session;
            _session = null;

            try
            {
                Send($"LOGOUT s={session}");
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "AniDB UDP logout failed");
            }
        }

        // AniDB UDP values are HTML-form encoded, not URL encoded: only "&" and newlines are escaped.
        private static string Encode(string value) => value.Replace("&", "&amp;").Replace("\r\n", "<br />").Replace("\n", "<br />");

        private string Authenticate()
        {
            var user = Encode(_configService.AniDbUsername);
            var pass = Encode(_configService.AniDbPassword);
            var (code, body) = Send($"AUTH user={user}&pass={pass}&protover=3&client={ClientName}&clientver={ClientVersion}&enc=UTF-8");

            if (code != 200 && code != 201)
            {
                throw MapError(code, body);
            }

            // "{session} LOGIN ACCEPTED"
            var session = body.Trim().Split(' ')[0];

            _lastUsed = DateTime.UtcNow;

            return session;
        }

        private (int Code, string Body) Send(string request)
        {
            _rateLimitService.WaitAndPulse("anidb-udp", PacketInterval);

            var reply = _transport.Exchange(request).Trim();
            var space = reply.IndexOf(' ');

            if (space < 3 || !int.TryParse(reply.AsSpan(0, space), out var code))
            {
                throw new AniDbException("Unexpected response from the AniDB UDP API");
            }

            return (code, reply.Substring(space + 1));
        }

        private static AniDbFileInfo ParseFile(string body)
        {
            // "FILE\n{fid}|{aid}|{eid}|{gid}"
            var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var parts = lines.Length > 1 ? lines[1].Trim().Split('|') : Array.Empty<string>();

            if (parts.Length < 4 ||
                !int.TryParse(parts[0], out var fid) ||
                !int.TryParse(parts[1], out var aid) ||
                !int.TryParse(parts[2], out var eid) ||
                !int.TryParse(parts[3], out var gid))
            {
                throw new AniDbException("Unexpected FILE response from the AniDB UDP API");
            }

            return new AniDbFileInfo { Fid = fid, Aid = aid, Eid = eid, Gid = gid };
        }

        private Exception MapError(int code, string body)
        {
            _session = null;

            switch (code)
            {
                case 555:
                case 504:
                    // One ban state for both AniDB APIs: AniDB bans the client/IP, and AniDbBannedCheck already reports it.
                    var until = DateTime.UtcNow + BanDuration;
                    _configService.AniDbBannedUntil = until;
                    _logger.Warn("AniDB banned this client (UDP {0}), backing off until {1:u}", code, until);

                    return new AniDbBannedException(until);
                case 500:
                    return new AniDbException("AniDB rejected the username or password");
                case 503:
                    return new AniDbClientException();
                default:
                    return new AniDbException($"AniDB UDP error {code}: {body}");
            }
        }
    }
}
