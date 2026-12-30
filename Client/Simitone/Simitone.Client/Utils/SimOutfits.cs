using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using System;
using System.Runtime.CompilerServices;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Sims list the outfits they own by number. Ones made before an expansion pack added a kind of outfit have
    /// nothing at its number, and the game fails when a script dresses them in it: nobody without winter clothes could
    /// go on vacation. This gives them something to wear for each kind they lack.
    /// </summary>
    public static class SimOutfits
    {
        private const int Formal = 30, Swimwear = 31, Sleepwear = 32, Winter = 33, HighFashion = 34;

        private static readonly ConditionalWeakTable<STR, object> Checked = new ConditionalWeakTable<STR, object>();

        /// <summary>
        /// Completes the outfits of every Sim on the lot. In co-op this has to come before the same tick on every side.
        /// </summary>
        public static void Complete(VM vm)
        {
            if (vm?.Context?.ObjectQueries == null || !vm.TS1) return;
            foreach (var entity in vm.Context.ObjectQueries.Avatars)
            {
                var sim = entity as VMAvatar;
                if (sim == null || sim.IsPet) continue;
                var strings = sim.Object.Resource.Get<STR>(sim.Object.OBJ.BodyStringID);
                if (strings == null || Checked.TryGetValue(strings, out _)) continue;
                Checked.Add(strings, null);
                Complete(sim, strings);
            }
        }

        private static void Complete(VMAvatar sim, STR strings)
        {
            var body = strings.GetString(1);
            var skin = strings.GetString(14)?.ToLowerInvariant();
            if (string.IsNullOrEmpty(body) || skin == null || strings.GetString(HighFashion) != null) return;

            //as VMSuitProvider works them out, so what the game already managed to dress them in stays the same
            var male = sim.GetPersonData(VMPersonDataVariable.Gender) == 0;
            var age = sim.GetPersonData(VMPersonDataVariable.PersonsAge);
            var child = age < 18 && age != 0;
            var lower = body.ToLowerInvariant();
            var build = child ? "chd" : lower.Contains("fat") ? "fat" : lower.Contains("skn") ? "skn" : "fit";
            var gender = male ? "m" : "f";
            var code = (child ? "u" : gender) + build;

            for (int i = 0; i <= HighFashion; i++)
            {
                if (strings.GetString(i) != null) continue;
                var outfit = "";
                switch (i)
                {
                    case Formal:
                        outfit = "f" + code + "_01,BODY=f" + code + skin + "_01";
                        break;
                    case Swimwear:
                        outfit = "n" + code + "_01,BODY=u" + code + skin + "_" + ((male && !child) ? "briefs" : "undies") + "01";
                        break;
                    case Sleepwear:
                        var pajamas = child ? "pjs" : "pajama";
                        outfit = pajamas + (child ? gender + "chd" : code) + "_01,BODY=" + pajamas + gender + skin + "_01";
                        break;
                    case Winter:
                        //what new Sims get (see SimTemplateCreateInfo)
                        var winter = "w100" + gender + (child ? "c" : "a") + build;
                        outfit = Exists(winter + "_original") ? winter + "_original,BODY=" + winter + skin + "_original" : body;
                        break;
                    case HighFashion:
                        outfit = body;
                        break;
                }
                strings.InsertString(i, new STRItem() { Value = outfit, Comment = "" });
            }
        }

        private static bool Exists(string mesh)
        {
            try
            {
                return Content.Get().AvatarAppearances.Get(mesh + ".apr") != null;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
