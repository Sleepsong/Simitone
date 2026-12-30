using System;
using System.IO;
using System.Linq;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// config.ini notes its own location, and the settings are then saved to wherever that says. In a copy of the user
    /// folder that is still the original, whose settings the copy would overwrite.
    /// </summary>
    public static class ConfigPath
    {
        /// <summary>
        /// Takes the location out of the config file if it is not this file's own. Call before the settings are read.
        /// </summary>
        public static void Check(string configFile)
        {
            try
            {
                if (!File.Exists(configFile)) return;
                var lines = File.ReadAllLines(configFile);
                var kept = lines.Where(x => !IsElsewhere(x, configFile)).ToArray();
                if (kept.Length != lines.Length) File.WriteAllLines(configFile, kept);
            }
            catch (Exception e)
            {
                Console.WriteLine("Could not check " + configFile + ": " + e.Message);
            }
        }

        private static bool IsElsewhere(string line, string configFile)
        {
            var split = line.IndexOf('=');
            if (split == -1 || line.Substring(0, split).Trim() != "ActivePath") return false;
            var path = line.Substring(split + 1).Trim();
            try
            {
                return path == "" || Path.GetFullPath(path) != Path.GetFullPath(configFile);
            }
            catch (Exception)
            {
                return true; //not a path here, eg. from another system
            }
        }
    }
}
