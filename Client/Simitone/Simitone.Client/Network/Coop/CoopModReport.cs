using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// How the mods (custom content) of a host and a guest differ, by name. The guest works it out on joining and sends
    /// it to the host, so that both players can be shown it and asked whether to go on.
    /// </summary>
    public class CoopModReport
    {
        //made up for by lending the guest the host's files
        public List<string> GuestLacks = new List<string>();
        public List<string> GuestDiffers = new List<string>(); //has another version of
        //the guest's own, not used while playing together as the host does not have them
        public List<string> HostLacks = new List<string>();
        //expansion packs, and files too large to send. These cannot be lent, so they end the connection
        public List<string> GuestMustInstall = new List<string>();

        /// <summary>Bytes of the host's files the guest would have to be sent.</summary>
        public long FetchSize;

        private const int MaxNames = 20000;
        private const int MaxNameLength = 80;
        private const int ShownNames = 8;

        public bool Any { get { return Lists().Any(x => x.Count > 0); } }

        /// <summary>Whether the two can play together if both players agree to it.</summary>
        public bool CanSync { get { return GuestMustInstall.Count == 0; } }

        private List<string>[] Lists()
        {
            return new[] { GuestLacks, GuestDiffers, HostLacks, GuestMustInstall };
        }

        /// <summary>Puts every list in order, each name once.</summary>
        public void Tidy()
        {
            foreach (var list in Lists())
            {
                var names = list.Select(Clean).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                list.Clear();
                list.AddRange(names);
            }
            GuestDiffers.RemoveAll(x => GuestLacks.Contains(x, StringComparer.OrdinalIgnoreCase));
        }

        //names come from the other player's game, and are shown in ours
        private static string Clean(string name)
        {
            var clean = new string((name ?? "").Where(x => !char.IsControl(x) && x != '[' && x != ']').ToArray()).Trim();
            if (clean.Length > MaxNameLength) clean = clean.Substring(0, MaxNameLength);
            return (clean == "") ? "(unnamed)" : clean;
        }

        public byte[] Pack()
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(FetchSize);
                    foreach (var list in Lists())
                    {
                        var count = Math.Min(list.Count, MaxNames);
                        writer.Write(count);
                        for (int i = 0; i < count; i++) writer.Write(list[i]);
                    }
                }
                return stream.ToArray();
            }
        }

        public static CoopModReport Unpack(byte[] data)
        {
            var report = new CoopModReport();
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                report.FetchSize = reader.ReadInt64();
                foreach (var list in report.Lists())
                {
                    var count = reader.ReadInt32();
                    if (count < 0 || count > MaxNames) throw new InvalidDataException("Bad name count " + count);
                    for (int i = 0; i < count; i++) list.Add(reader.ReadString());
                }
            }
            report.Tidy();
            return report;
        }

        /// <summary>
        /// Who is missing what, one line for each, for the host or the guest to read. Names are cut short after a few
        /// unless all are wanted.
        /// </summary>
        public string Describe(bool toHost, string guestName, bool all = false)
        {
            if (string.IsNullOrWhiteSpace(guestName)) guestName = "Your guest";
            var guest = toHost ? Clean(guestName) + " is" : "You are";
            var guestHas = toHost ? Clean(guestName) + " has" : "You have";
            var host = toHost ? "You are" : "The host is";
            var lines = new List<string>();
            Add(lines, guest + " missing", GuestMustInstall.Concat(GuestLacks), all);
            Add(lines, guestHas + " a different version of", GuestDiffers, all);
            Add(lines, host + " missing", HostLacks, all);
            return string.Join("\n", lines);
        }

        private static void Add(List<string> lines, string who, IEnumerable<string> names, bool all)
        {
            var list = names.ToList();
            if (list.Count == 0) return;
            var shown = (all || list.Count <= ShownNames + 1) ? list : list.Take(ShownNames).ToList();
            lines.Add(who + ": " + string.Join(", ", shown) + ((shown.Count < list.Count) ? " and " + (list.Count - shown.Count) + " more" : "") + ".");
        }

        /// <summary>The same for two reports that name the same differences.</summary>
        public string Fingerprint { get { return Describe(false, null, true); } }

        /// <summary>True if <see cref="Describe"/> leaves out names unless asked for all.</summary>
        public bool TooLongToShow { get { return Describe(true, "") != Describe(true, "", true); } }
    }
}
