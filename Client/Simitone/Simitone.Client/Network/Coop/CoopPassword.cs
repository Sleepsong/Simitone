using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// Checks that a guest knows the host's password without sending it: the guest mixes it with a salt the host made
    /// up for that one question, and the host does the same. The mixing is slow on purpose, so that someone who
    /// listened in cannot quickly try every word against what they heard.
    /// </summary>
    public static class CoopPassword
    {
        public const int MaxLength = 32;
        public const int SaltSize = 16;
        public const int ProofSize = 32;
        private const int Rounds = 50000;

        public static byte[] NewSalt()
        {
            return RandomNumberGenerator.GetBytes(SaltSize);
        }

        public static byte[] Prove(string password, byte[] salt)
        {
            return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Rounds, HashAlgorithmName.SHA256, ProofSize);
        }

        public static bool Check(string password, byte[] salt, byte[] proof)
        {
            return CryptographicOperations.FixedTimeEquals(Prove(password, salt), proof);
        }
    }

    /// <summary>
    /// Counts wrong passwords by the address they came from, over every connection from there.
    /// </summary>
    public class CoopPasswordGuard
    {
        private const int MaxWrong = 10;
        private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

        private readonly Dictionary<string, List<DateTime>> Wrong = new Dictionary<string, List<DateTime>>();

        private static string AddressOf(string endpoint)
        {
            var port = endpoint.LastIndexOf(':');
            return (port < 0) ? endpoint : endpoint.Substring(0, port);
        }

        public bool IsBlocked(string endpoint)
        {
            if (!Wrong.TryGetValue(AddressOf(endpoint), out var times)) return false;
            times.RemoveAll(x => x < DateTime.UtcNow - Window);
            return times.Count >= MaxWrong;
        }

        public void NoteWrong(string endpoint)
        {
            var address = AddressOf(endpoint);
            if (!Wrong.TryGetValue(address, out var times)) Wrong[address] = times = new List<DateTime>();
            times.Add(DateTime.UtcNow);
        }

        public void NoteRight(string endpoint)
        {
            Wrong.Remove(AddressOf(endpoint));
        }
    }
}
