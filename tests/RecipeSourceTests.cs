using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Hd2Mod;
using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>An install list's GitHub step is read from the author's copy first; the window's
    /// download line is told each source as it is tried, so it names the author's copy when the
    /// file comes from there.</summary>
    public partial class OnlineSources
    {
        string PlanWithCopy(string sha) => @"{""recipes"":[{""id"":""cape"",""title"":""Cape"",""steps"":[
            {""name"":""Cape Colours"",""guid"":""4a018c18-b228-450f-b462-ef198bdc1788"",""github"":""someone/cape"",""main"":true,
             ""mirror"":{""tag"":""v2.0"",""asset"":""f2.zip"",""sha256"":""" + sha + @""",""size"":" + zips["f2"].Length + @"}}]}]}";

        static string Sha(byte[] b)
        {
            using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
        }

        [Fact]
        public void A_steps_download_line_names_the_authors_copy_and_GitHub_only_when_it_falls_back()
        {
            // the author's copy, laid out as GitHub's release files (Mirror.ReleaseFile), served by the fake
            Mirror.Base = baseUrl + "cdn";
            zips["github/someone/cape/releases/download/v2.0/f2"] = zips["f2"];
            try
            {
                // must-pass: the copy holds the listed file, and the line names the copy's host, not GitHub
                Recipes.TestText = PlanWithCopy(Sha(zips["f2"]));
                var step = Recipes.Kept().Single().Steps.Single();
                var said = new List<string>();
                var file = Recipes.Download(step, null, said.Add);
                Assert.Equal(new[] { "GitHub", "localhost" }, said);
                Assert.Equal(Sha(zips["f2"]), Sha(File.ReadAllBytes(file)));
                File.Delete(file);

                // must-fail: the copy is not the file the list names, so it comes from GitHub, and the line says so
                Recipes.TestText = PlanWithCopy(new string('0', 64));
                step = Recipes.Kept().Single().Steps.Single();
                said.Clear();
                try { file = Recipes.Download(step, null, said.Add); File.Delete(file); }
                catch (ModError) { }                     // GitHub's newest may not hold the Guid: the line is what is checked
                Assert.Equal(new[] { "GitHub", "localhost", "GitHub" }, said);
            }
            finally
            {
                Recipes.TestText = null;
                Mirror.Base = null;
            }
        }
    }
}
