using System.Globalization;
using System.Xml;

namespace Cta.Tests.Core;

internal static class XUnitTestFile
{
    public static void Write(string path, int results, int outputSize)
    {
        var output = new string('x', outputSize);
        using var writer = XmlWriter.Create(path);
        writer.WriteStartElement("assemblies");
        writer.WriteStartElement("assembly");
        writer.WriteAttributeString("name", "Sample.dll");
        writer.WriteAttributeString("total", results.ToString(CultureInfo.InvariantCulture));
        writer.WriteStartElement("collection");

        for (var i = 0; i < results; i++)
        {
            writer.WriteStartElement("test");
            writer.WriteAttributeString(
                "name",
                string.Create(CultureInfo.InvariantCulture, $"Sample.Class{i % 100}.Test{i}")
            );
            writer.WriteAttributeString("result", "Pass");
            writer.WriteAttributeString("time", "0.001");
            if (outputSize > 0)
            {
                writer.WriteElementString("output", output);
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }
}
