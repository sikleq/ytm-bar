using YtmBar.Shell;

namespace YtmBar.Tests;

public sealed class MenuCloserTests
{
    [Fact]
    public void NewPressOutsideMenu_Closes() => Assert.True(MenuCloser.IsOutsideClick(wasDown: false, isDown: true, overMenu: false));

    [Fact]
    public void PressOnMenu_KeepsItOpen() => Assert.False(MenuCloser.IsOutsideClick(wasDown: false, isDown: true, overMenu: true));

    [Fact]
    public void ButtonHeldSinceOpening_KeepsItOpen() => Assert.False(MenuCloser.IsOutsideClick(wasDown: true, isDown: true, overMenu: false));

    [Fact]
    public void NoPress_KeepsItOpen() => Assert.False(MenuCloser.IsOutsideClick(wasDown: false, isDown: false, overMenu: false));
}
