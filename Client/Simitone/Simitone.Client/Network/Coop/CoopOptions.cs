using System;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// Co-op is experimental and has no menus yet. It is switched on with environment variables:
    ///   SIMITONE_COOP_HOST=1            host: let others join this game, from the neighbourhood screen on (default port 37565)
    ///   SIMITONE_COOP_HOST=40000        host on this port instead
    ///   SIMITONE_COOP_JOIN=192.168.1.5  guest: join this host instead of showing the neighbourhood
    ///   SIMITONE_COOP_JOIN=host:40000   guest: join on this port
    /// Nothing changes unless one of them is set.
    /// </summary>
    public static class CoopOptions
    {
        /// <summary>The port to host on, or 0 when not hosting.</summary>
        public static readonly int HostPort;

        private static string GuestSpeedFile { get { return System.IO.Path.Combine(CoopContentScanner.CacheRoot, "guestspeed.txt"); } }
        private static bool? GuestSpeed;

        /// <summary>
        /// Guests may set the game speed for everyone. Off: they can only pause, and end a pause of their own. Remembered.
        /// </summary>
        public static bool GuestsControlSpeed
        {
            get
            {
                if (GuestSpeed == null)
                {
                    try { GuestSpeed = System.IO.File.Exists(GuestSpeedFile) && System.IO.File.ReadAllText(GuestSpeedFile).Trim() == "1"; }
                    catch (Exception) { GuestSpeed = false; }
                }
                return GuestSpeed.Value;
            }
            set
            {
                GuestSpeed = value;
                try
                {
                    System.IO.Directory.CreateDirectory(CoopContentScanner.CacheRoot);
                    System.IO.File.WriteAllText(GuestSpeedFile, value ? "1" : "0");
                }
                catch (Exception) { } //then it lasts until the game is closed
            }
        }

        private static string JoinAddress;

        /// <summary>True until the host to join has been taken with <see cref="TakeJoin"/>.</summary>
        public static bool JoinPending { get { return JoinAddress != null; } }

        static CoopOptions()
        {
            var host = Environment.GetEnvironmentVariable("SIMITONE_COOP_HOST");
            if (!string.IsNullOrWhiteSpace(host))
            {
                if (!int.TryParse(host, out HostPort) || HostPort < 1024 || HostPort > 65535) HostPort = CoopProtocol.DefaultPort;
            }
            JoinAddress = Environment.GetEnvironmentVariable("SIMITONE_COOP_JOIN");
            if (string.IsNullOrWhiteSpace(JoinAddress)) JoinAddress = null;
        }

        /// <summary>
        /// The host to join instead of showing the neighbourhood, once per run.
        /// </summary>
        public static bool TakeJoin(out string address)
        {
            address = JoinAddress;
            JoinAddress = null;
            return address != null;
        }
    }
}
