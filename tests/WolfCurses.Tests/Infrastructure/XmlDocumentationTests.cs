// Created by Maxwolf (bigmaxwolf.com)
// Timestamp 12/06/2026

using System.IO;
using System.Xml.Linq;
using Xunit;

namespace WolfCurses.Tests.Infrastructure
{
    /// <summary>
    ///     The library builds its XML documentation file (feature request 9), which is what <c>dotnet pack</c> puts
    ///     in <c>lib/net11.0/</c> beside the DLL so consuming apps get IntelliSense. The build copies it next to the
    ///     referenced assembly, so the test finds it there.
    /// </summary>
    public class XmlDocumentationTests
    {
        [Fact]
        public void TheLibraryShipsItsXmlDocumentationBesideTheAssembly()
        {
            var assembly = typeof(SimulationApp).Assembly.Location;
            var xml = Path.ChangeExtension(assembly, ".xml");

            Assert.True(File.Exists(xml), $"Expected {xml} beside the library.");

            var members = XDocument.Load(xml).Root?.Element("members");
            Assert.NotNull(members);
            Assert.Contains(members.Elements("member"),
                m => (string) m.Attribute("name") == "M:WolfCurses.SimulationApp.Post(System.Action)");
        }
    }
}
