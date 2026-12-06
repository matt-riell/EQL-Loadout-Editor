namespace EqlLoadouts.App;

/// <summary>The optional check for a newer release.</summary>
public partial class MainViewModel
{
    private string? _newerRelease;
    private bool _checkingForUpdates;

    /// <summary>On by default. When on, the editor asks GitHub for the latest release at startup.</summary>
    public bool CheckForUpdates
    {
        get => _store.Current.CheckForUpdates;
        set
        {
            if (value == _store.Current.CheckForUpdates)
            {
                return;
            }

            _store.SetCheckForUpdates(value);
            Raise();
            if (value)
            {
                _ = CheckForUpdatesAsync();
            }
            else
            {
                ShowNewerRelease(null);
            }
        }
    }

    public bool HasNewerRelease => _newerRelease is not null;

    public string NewerReleaseText => _newerRelease is null ? string.Empty : $"Version {_newerRelease.TrimStart('v', 'V')} is available";

    public static string ReleasesPage => UpdateCheck.ReleasesPage;

    /// <summary>Asks for the latest release when the check is on. Failures are quiet: the chip just does not appear.</summary>
    public async Task CheckForUpdatesAsync()
    {
        if (!CheckForUpdates || _checkingForUpdates)
        {
            return;
        }

        _checkingForUpdates = true;
        try
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var tag = await UpdateCheck.NewerReleaseAsync(cancel.Token);
            if (!_disposed && CheckForUpdates)
            {
                ShowNewerRelease(tag);
            }
        }
        finally
        {
            _checkingForUpdates = false;
        }
    }

    private void ShowNewerRelease(string? tag)
    {
        _newerRelease = tag;
        Raise(nameof(HasNewerRelease));
        Raise(nameof(NewerReleaseText));
    }
}
