using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.Core.Tests;

public class GameFolderLocatorTests
{
    private const string Folder = @"C:\Users\Public\Daybreak Game Company\Installed Games\EverQuest Legends";

    [Theory]
    [InlineData(Folder + @"\Uninstaller.exe")]
    [InlineData("\"" + Folder + "\\Uninstaller.exe\" /S")]
    [InlineData(Folder + @"\Uninstaller.exe /S")]
    [InlineData(Folder + @"\Everquest.ico,0")]
    public void Takes_the_folder_from_an_uninstall_value(string value)
    {
        Assert.Equal(Folder, GameFolderLocator.FolderOfFile(value));
    }

    [Fact]
    public void Picks_the_first_folder_that_holds_the_game()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var empty = Directory.CreateDirectory(Path.Combine(root.FullName, "empty")).FullName;
            var game = Directory.CreateDirectory(Path.Combine(root.FullName, "game")).FullName;
            File.WriteAllText(Path.Combine(game, "eqclient.ini"), "[Defaults]");

            Assert.False(GameFolderLocator.IsGameFolder(empty));
            Assert.True(GameFolderLocator.IsGameFolder(game));
            Assert.Equal(game, GameFolderLocator.FirstGameFolder([null, "", Path.Combine(root.FullName, "missing"), empty, game + "\\"]));
            Assert.Null(GameFolderLocator.FirstGameFolder([empty]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
