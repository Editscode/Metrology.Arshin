using System.Xml.Serialization;
using V2020Application = Metrology.Arshin.XmlImport.V2020.Application;
using V2022Application = Metrology.Arshin.XmlImport.V2022.Application;

namespace Metrology.Arshin.Tests;

public sealed class ArshinXmlImportModelTests
{
    [Fact]
    public void V2022Application_ModelCanBeUsedWithXmlSerializer()
    {
        var application = new V2022Application();
        var serializer = new XmlSerializer(typeof(V2022Application));

        Assert.NotNull(serializer);
        Assert.NotNull(application.Result);
    }

    [Fact]
    public void V2020Application_ModelCanBeUsedWithXmlSerializer()
    {
        var application = new V2020Application();
        var serializer = new XmlSerializer(typeof(V2020Application));

        Assert.NotNull(serializer);
        Assert.NotNull(application.Result);
    }
}
