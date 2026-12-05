using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Hd2Mod.Tests
{
    /// <summary>The disabled primary (Deploy) button reads as a quiet, temporary
    /// unavailability, not a hazard sign: Ground700 ground, Muted label, no glow, no stripes.
    /// Static assertions on the markup: a WPF control template has no pure seam to render in tests.</summary>
    public class VisualFeedbackTests
    {
        static readonly string Repo = FindRepo();

        static string FindRepo()
        {
            for (var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, @"gui\QuickDeploy\App.xaml"))) return d.FullName;
            throw new FileNotFoundException(@"no gui\QuickDeploy\App.xaml above " + AppDomain.CurrentDomain.BaseDirectory);
        }

        /// <summary>The Primary style, from its opening tag to its closing tag.</summary>
        static string PrimaryStyle()
        {
            var xaml = File.ReadAllText(Path.Combine(Repo, @"gui\QuickDeploy\App.xaml"));
            int start = xaml.IndexOf("<Style x:Key=\"Primary\"", StringComparison.Ordinal);
            Assert.True(start >= 0, "no Primary style in App.xaml");
            int end = xaml.IndexOf("</Style>", start, StringComparison.Ordinal);
            Assert.True(end > start, "Primary style has no closing tag");
            return xaml.Substring(start, end + "</Style>".Length - start);
        }

        /// <summary>The IsEnabled=False trigger inside the Primary control template.</summary>
        static string DisabledTrigger()
        {
            var m = Regex.Match(PrimaryStyle(),
                @"<Trigger\s+Property=""IsEnabled""\s+Value=""False""[^>]*>.*?</Trigger>",
                RegexOptions.Singleline);
            Assert.True(m.Success, "no IsEnabled=False trigger on the Primary button");
            return m.Value;
        }

        [Fact]
        public void Disabled_primary_has_a_quiet_ground()
        {
            Assert.Matches(@"<Setter[^>]*Property=""Background""[^>]*Value=""\{StaticResource Ground700\}""", DisabledTrigger());
        }

        [Fact]
        public void Disabled_primary_has_a_muted_label()
        {
            Assert.Matches(@"<Setter[^>]*Property=""Foreground""[^>]*Value=""\{StaticResource Muted\}""", DisabledTrigger());
        }

        [Fact]
        public void Disabled_primary_has_no_glow()
        {
            Assert.Matches(@"<Setter[^>]*Property=""Effect""[^>]*Value=""\{x:Null\}""", DisabledTrigger());
        }

        [Fact]
        public void Disabled_primary_has_no_stripes()
        {
            Assert.DoesNotContain("stripes", PrimaryStyle(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
