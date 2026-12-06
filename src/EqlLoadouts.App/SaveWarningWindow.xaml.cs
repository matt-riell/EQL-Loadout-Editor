using System.Windows;

namespace EqlLoadouts.App;

public partial class SaveWarningWindow : Window
{
    public SaveWarningWindow(bool canWaitForCamp)
    {
        InitializeComponent();
        if (canWaitForCamp)
        {
            CampNote.Visibility = Visibility.Visible;
            CampButton.Visibility = Visibility.Visible;
            CampButton.IsDefault = true;
        }
        else
        {
            SaveNowButton.Style = (Style)FindResource("AccentButton");
            SaveNowButton.IsDefault = true;
        }
    }

    public bool DontShowAgain => DontShowBox.IsChecked == true;

    /// <summary>True when the save should wait until the character camps to character select.</summary>
    public bool WaitForCamp { get; private set; }

    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void Camp_Click(object sender, RoutedEventArgs e)
    {
        WaitForCamp = true;
        DialogResult = true;
    }
}
