using Platen.Core.Scanner;
using Xunit;

namespace Platen.Tests;

public sealed class EsclXmlCodecTests {
    private const string SampleCapabilitiesXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <scan:ScannerCapabilities xmlns:scan="http://schemas.hp.com/imaging/escl/2011/05/03" xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm">
          <pwg:Version>2.5</pwg:Version>
          <scan:Platen>
            <scan:PlatenInputCaps>
              <scan:MinWidth>8</scan:MinWidth>
              <scan:MaxWidth>2550</scan:MaxWidth>
              <scan:MinHeight>8</scan:MinHeight>
              <scan:MaxHeight>3508</scan:MaxHeight>
              <scan:SettingProfiles>
                <scan:SettingProfile>
                  <scan:ColorModes>
                    <scan:ColorMode>Grayscale8</scan:ColorMode>
                    <scan:ColorMode>RGB24</scan:ColorMode>
                  </scan:ColorModes>
                  <scan:DocumentFormats>
                    <pwg:DocumentFormat>image/jpeg</pwg:DocumentFormat>
                  </scan:DocumentFormats>
                  <scan:SupportedResolutions>
                    <scan:DiscreteResolutions>
                      <scan:DiscreteResolution><scan:XResolution>75</scan:XResolution><scan:YResolution>75</scan:YResolution></scan:DiscreteResolution>
                      <scan:DiscreteResolution><scan:XResolution>300</scan:XResolution><scan:YResolution>300</scan:YResolution></scan:DiscreteResolution>
                      <scan:DiscreteResolution><scan:XResolution>1200</scan:XResolution><scan:YResolution>1200</scan:YResolution></scan:DiscreteResolution>
                    </scan:DiscreteResolutions>
                  </scan:SupportedResolutions>
                </scan:SettingProfile>
              </scan:SettingProfiles>
            </scan:PlatenInputCaps>
          </scan:Platen>
          <scan:Adf>
            <scan:AdfSimplexInputCaps>
              <scan:MinWidth>8</scan:MinWidth>
              <scan:MaxWidth>2550</scan:MaxWidth>
              <scan:MinHeight>8</scan:MinHeight>
              <scan:MaxHeight>4200</scan:MaxHeight>
              <scan:SettingProfiles>
                <scan:SettingProfile>
                  <scan:SupportedResolutions>
                    <scan:DiscreteResolutions>
                      <scan:DiscreteResolution><scan:XResolution>200</scan:XResolution><scan:YResolution>200</scan:YResolution></scan:DiscreteResolution>
                      <scan:DiscreteResolution><scan:XResolution>600</scan:XResolution><scan:YResolution>600</scan:YResolution></scan:DiscreteResolution>
                    </scan:DiscreteResolutions>
                  </scan:SupportedResolutions>
                </scan:SettingProfile>
              </scan:SettingProfiles>
            </scan:AdfSimplexInputCaps>
            <scan:FeederCapacity>50</scan:FeederCapacity>
            <scan:AdfOptions>
              <scan:AdfOption>DetectPaperLoaded</scan:AdfOption>
            </scan:AdfOptions>
          </scan:Adf>
        </scan:ScannerCapabilities>
        """;

    [Fact]
    public void ParseCapabilitiesReadsPlatenAndAdfBounds() {
        var caps = EsclXmlCodec.ParseCapabilities(SampleCapabilitiesXml);

        Assert.Equal("2.5", caps.Version);
        Assert.NotNull(caps.Platen);
        Assert.NotNull(caps.Adf);
        Assert.Equal(2550, caps.Platen!.MaxWidth);
        Assert.Equal(3508, caps.Platen.MaxHeight);
        Assert.Equal(4200, caps.Adf!.MaxHeight);
        Assert.Equal(50, caps.FeederCapacity);
        Assert.True(caps.SupportsAdfPaperDetect);
        Assert.Contains(1200, caps.Platen.Resolutions);
        Assert.DoesNotContain(1200, caps.Adf.Resolutions);
    }

    [Fact]
    public void BuildScanSettingsXmlClampsAdfDpiToSupportedMax() {
        var caps = EsclXmlCodec.ParseCapabilities(SampleCapabilitiesXml);
        var req = new ScanRequest(ScanSourceMode.Feeder, 1200, ScanColourMode.Greyscale, ScanIntent.Document, PaperSizeOption.A4);

        var xml = EsclXmlCodec.BuildScanSettingsXml(req, useFeeder: true, caps);

        Assert.Contains("<pwg:InputSource>Feeder</pwg:InputSource>", xml);
        Assert.Contains("<scan:ColorMode>Grayscale8</scan:ColorMode>", xml);
        Assert.Contains("<scan:XResolution>600</scan:XResolution>", xml);
        Assert.Contains("<pwg:Width>2480</pwg:Width>", xml);
    }

    [Fact]
    public void ParseStatusDetectsStuckJobsAndLoadedAdf() {
        const string statusXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <scan:ScannerStatus xmlns:scan="http://schemas.hp.com/imaging/escl/2011/05/03" xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm">
              <pwg:State>Processing</pwg:State>
              <scan:AdfState>ScannerAdfLoaded</scan:AdfState>
              <scan:Jobs>
                <scan:JobInfo>
                  <pwg:JobUri>/eSCL/ScanJobs/abc-123</pwg:JobUri>
                  <pwg:JobUuid>abc-123</pwg:JobUuid>
                  <scan:Age>1920</scan:Age>
                  <pwg:ImagesCompleted>0</pwg:ImagesCompleted>
                  <pwg:ImagesToTransfer>1</pwg:ImagesToTransfer>
                  <pwg:JobState>Processing</pwg:JobState>
                </scan:JobInfo>
              </scan:Jobs>
            </scan:ScannerStatus>
            """;

        var status = EsclXmlCodec.ParseStatus(statusXml);

        Assert.True(status.IsAdfLoaded);
        Assert.Single(status.ActiveJobs);
        Assert.Equal("/eSCL/ScanJobs/abc-123", status.ActiveJobs[0].JobUri);
        Assert.Equal(1920, status.ActiveJobs[0].AgeSeconds);
    }

    [Fact]
    public void ParseConsumablesExtractsBlackAndColourLevels() {
        const string xml = """
            <ConsumableConfigDyn xmlns="http://www.hp.com/schemas/imaging/con/ledm/consumableconfigdyn/2007/11/19">
              <ConsumableInfo>
                <ConsumableLabelCode>CMY</ConsumableLabelCode>
                <ConsumablePercentageLevelRemaining>30</ConsumablePercentageLevelRemaining>
                <ConsumableStation>0</ConsumableStation>
              </ConsumableInfo>
              <ConsumableInfo>
                <ConsumableLabelCode>K</ConsumableLabelCode>
                <ConsumablePercentageLevelRemaining>50</ConsumablePercentageLevelRemaining>
                <ConsumableStation>1</ConsumableStation>
              </ConsumableInfo>
            </ConsumableConfigDyn>
            """;

        var levels = EsclXmlCodec.ParseConsumables(xml);

        Assert.Equal(2, levels.Count);
        Assert.Equal("K", levels[0].LabelCode);
        Assert.Equal(50, levels[0].PercentageRemaining);
        Assert.Equal("CMY", levels[1].LabelCode);
        Assert.Equal(30, levels[1].PercentageRemaining);
    }

    [Fact]
    public void JobUriValidationAcceptsSameDevicePathsAndRejectsHijacks() {
        Assert.True(EsclScannerClient.TryResolveValidatedJobUri("192.168.1.118", "/eSCL/ScanJobs/job-1", out var u1));
        Assert.Equal("http://192.168.1.118/eSCL/ScanJobs/job-1", u1.ToString());
        Assert.Equal("http://192.168.1.118/eSCL/ScanJobs/job-1/NextDocument", EsclScannerClient.BuildNextDocumentUri(u1).ToString());

        Assert.True(EsclScannerClient.TryResolveValidatedJobUri("192.168.1.118", "ScanJobs/job-2", out var u2));
        Assert.Equal("http://192.168.1.118/eSCL/ScanJobs/job-2", u2.ToString());

        Assert.False(EsclScannerClient.TryResolveValidatedJobUri("192.168.1.118", "//evil.example/eSCL/ScanJobs/job-3", out _));
        Assert.False(EsclScannerClient.TryResolveValidatedJobUri("192.168.1.118", "http://10.0.0.5/eSCL/ScanJobs/job-4", out _));
        Assert.False(EsclScannerClient.TryResolveValidatedJobUri("192.168.1.118", "/eSCL/ScanJobs/../../etc/passwd", out _));
    }
}
