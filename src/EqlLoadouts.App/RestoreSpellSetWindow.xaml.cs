using System.Windows;

namespace EqlLoadouts.App;

public partial class RestoreSpellSetWindow : Window
{
    public RestoreSpellSetWindow(string setText, string gameState)
    {
        InitializeComponent();
        BodyText.Text = setText
            + "\n\nRestoring writes this spell set back. If you are still in the world, the game will overwrite the file again."
            + "\n\n" + gameState;
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
