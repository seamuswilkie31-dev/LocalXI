using LocalXI.Core.Server;

namespace LocalXI.Core.Tests;

// Item names like hume_♂_mannequin crashed xi_map on Windows with a non-Western language for non-Unicode programs.

public class CodePageTests
{
    private const string MsvcManifest = """
        <assembly xmlns='urn:schemas-microsoft-com:asm.v1' manifestVersion='1.0'>
          <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3">
            <security>
              <requestedPrivileges>
                <requestedExecutionLevel level='asInvoker' uiAccess='false' />
              </requestedPrivileges>
            </security>
          </trustInfo>
        </assembly>
        """;

    [Fact]
    public void WithUtf8_AddsTheCodePageAndKeepsTheRest()
    {
        var updated = Utf8CodePage.WithUtf8(MsvcManifest)!;
        Assert.Contains("<activeCodePage xmlns=\"http://schemas.microsoft.com/SMI/2019/WindowsSettings\">UTF-8</activeCodePage>", updated);
        Assert.Contains("requestedExecutionLevel level='asInvoker'", updated);
        Assert.EndsWith("</assembly>", updated.TrimEnd());
        System.Xml.Linq.XDocument.Parse(updated);
    }

    [Fact]
    public void WithUtf8_LeavesAManifestThatAlreadyHasOneAlone()
    {
        Assert.Null(Utf8CodePage.WithUtf8(Utf8CodePage.WithUtf8(MsvcManifest)));
    }

    [Fact]
    public void WithUtf8_MakesAManifestForAProgramWithout()
    {
        System.Xml.Linq.XDocument.Parse(Utf8CodePage.WithUtf8(null)!);
    }
}
