using GearHub.Providers.Windows.Logitech;
using Xunit;

namespace GearHub.Core.Tests;

public class LogitechUsbNameTests
{
    [Fact]
    public void ParsesVidAndPidFromHidPath()
    {
        const string path = @"\\?\hid#vid_046d&pid_0adf&mi_00#7&3ad8dff3&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}";

        Assert.True(LogitechUsbName.TryParseVidPid(path, out var vid, out var pid));
        Assert.Equal("046D", vid);
        Assert.Equal("0ADF", pid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"\\?\hid#vid_zzzz&pid_0adf")]
    [InlineData(@"\\?\hid#vid_046d")]
    public void RejectsPathsWithoutVidAndPid(string? path)
        => Assert.False(LogitechUsbName.TryParseVidPid(path, out _, out _));

    [Theory]
    [InlineData("\u0010")]
    [InlineData("   ")]
    [InlineData("123")]
    public void RejectsUnusableNames(string name)
        => Assert.False(LogitechUsbName.IsUsableName(name));

    [Fact]
    public void AcceptsRealProductName()
        => Assert.True(LogitechUsbName.IsUsableName("G435 Wireless Gaming Headset"));
}
