using MonoTorrent;

namespace NzbDrone.Core.Indexers
{
    public static class MagnetInfoHash
    {
        public static string TryGet(string magnetUrl)
        {
            try
            {
                return MagnetLink.Parse(magnetUrl).InfoHashes.V1OrV2.ToHex();
            }
            catch
            {
                return null;
            }
        }
    }
}
