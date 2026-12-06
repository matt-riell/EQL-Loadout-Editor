using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using EqlLoadouts.Core.Content;
using EqlLoadouts.Core.Ini;
using EqlLoadouts.Core.Loadouts;

namespace EqlLoadouts.App;

/// <summary>One spell set the game may have overwritten. The snapshot is the copy to restore.</summary>
public sealed class SpellOverwriteNotice
{
    public SpellOverwriteNotice(string path, SpellGemSet snapshot, int changed, int spells)
    {
        Path = path;
        Snapshot = snapshot;
        Changed = changed;
        Spells = spells;
        Label = snapshot.Name.Length == 0
            ? string.Create(CultureInfo.InvariantCulture, $"Spell set {snapshot.Index}")
            : string.Create(CultureInfo.InvariantCulture, $"Spell set {snapshot.Index} \"{snapshot.Name}\"");
        var gems = changed == 1 ? "gem differs" : "gems differ";
        Text = string.Create(CultureInfo.InvariantCulture, $"{Label} may have been overwritten. {changed} of {spells} {gems} from the copy in the editor.");
    }

    public string Path { get; }

    public SpellGemSet Snapshot { get; }

    public int Changed { get; }

    public int Spells { get; }

    public string Label { get; }

    public string Text { get; }
}

public sealed partial class MainViewModel
{
    public string SpellOverwriteGuidance =>
        "Exit to the character select screen, then restore this set. Restoring while you are in the world lets the game overwrite it again.";

    private readonly List<SpellOverwriteNotice> _spellOverwrites = [];
    private string _spellOverwriteBanner = string.Empty;
    private bool _showSpellOverwriteBanner;

    /// <summary>Suspect sets for the character file open in the spell editor.</summary>
    public ObservableCollection<SpellOverwriteNotice> SpellOverwrites { get; } = [];

    public bool HasSpellOverwrites => SpellOverwrites.Count > 0;

    public string SpellOverwriteBanner
    {
        get => _spellOverwriteBanner;
        private set => SetProperty(ref _spellOverwriteBanner, value);
    }

    public bool ShowSpellOverwriteBanner
    {
        get => _showSpellOverwriteBanner;
        private set => SetProperty(ref _showSpellOverwriteBanner, value);
    }

    /// <summary>Writes the snapshotted set back onto disk. Every other set stays as it is on disk.</summary>
    public SaveResult RestoreSpellOverwrite(SpellOverwriteNotice notice)
    {
        LoadedIniFile disk;
        try
        {
            disk = IniFile.Load(notice.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not read {Path.GetFileName(notice.Path)} to restore the spell set. {ex.Message}";
            return SaveResult.Failed(Status);
        }

        var section = disk.Document.Find("SpellLoadouts");
        if (section is null)
        {
            section = new IniSection("SpellLoadouts");
            disk.Document.Sections.Add(section);
        }

        SpellGems.WriteSet(section, notice.Snapshot);
        var newText = disk.Document.Write();
        var write = new PendingFileWrite(notice.Path, newText, disk.Encoding);
        SuppressOwnWrites([write]);
        SaveResult? result = null;
        try
        {
            result = GameFileSaver.Save(
                GameDirectory,
                [write],
                DateTimeOffset.Now,
                keepModifiedCopies: IsDebugBuild && _store.Current.SaveModifiedCopies);
            // The watcher reports this write after suppression ends. Recording the stamp keeps it from
            // looking like a game update, unless a game update is already held and still needs a refresh.
            if (!_heldGameChanges.Contains(notice.Path))
            {
                RememberOwnStamps(result);
            }
        }
        finally
        {
            ReleaseOwnWrites([write], result);
        }

        if (!result.Success)
        {
            Status = result.Message;
            return result;
        }

        ApplyRestoredSpellSet(notice, newText);
        _spellOverwrites.Remove(notice);
        SyncSpellOverwriteList();
        Status = string.Create(CultureInfo.InvariantCulture, $"Restored {notice.Label}. Backup: {result.BackupDirectory}");
        return result;
    }

    /// <summary>Drops the warning and leaves the game's gems on disk.</summary>
    public void KeepSpellOverwrite(SpellOverwriteNotice notice)
    {
        if (!_spellOverwrites.Remove(notice))
        {
            return;
        }

        SyncSpellOverwriteList();
        Status = string.Create(CultureInfo.InvariantCulture, $"Kept the game's version of {notice.Label}.");
    }

    private void NoteSpellOverwrite(string path)
    {
        if (_sourceCharacter is null || !SamePath(_sourceCharacter.Path, path))
        {
            return;
        }

        if (KindOf(path) != LoadoutFileKind.Character)
        {
            return;
        }

        // Compare with the copy last loaded or saved, not the edited document, so unsaved edits
        // are not mistaken for the game overwriting a set. That copy is also what Restore writes back.
        var savedSection = IniDocument.Parse(_sourceCharacter.OriginalText).Find("SpellLoadouts");
        if (savedSection is null)
        {
            return;
        }

        LoadedIniFile disk;
        try
        {
            disk = IniFile.Load(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        var diskSection = disk.Document.Find("SpellLoadouts");
        if (diskSection is null)
        {
            return;
        }

        var savedSets = SpellGems.Read(savedSection);
        foreach (var suspect in SpellSetOverwrite.Find(savedSets, SpellGems.Read(diskSection)))
        {
            if (_spellOverwrites.Any(notice => SamePath(notice.Path, path) && notice.Snapshot.Index == suspect.Index))
            {
                continue;
            }

            var saved = savedSets.First(set => set.Index == suspect.Index);
            _spellOverwrites.Add(new SpellOverwriteNotice(path, CopySet(saved), suspect.Changed, suspect.Spells));
        }

        SyncSpellOverwriteList();
    }

    /// <summary>
    /// After this app writes a character file, drops the warnings for sets that are now on disk
    /// exactly as their snapshot. Restoring them would change nothing.
    /// </summary>
    private void DropResolvedSpellOverwrites(string path, string diskText)
    {
        if (!_spellOverwrites.Any(notice => SamePath(notice.Path, path)))
        {
            return;
        }

        var section = IniDocument.Parse(diskText).Find("SpellLoadouts");
        if (section is null)
        {
            return;
        }

        var disk = SpellGems.Read(section);
        var removed = _spellOverwrites.RemoveAll(notice =>
            SamePath(notice.Path, path)
            && SpellSetOverwrite.Matches(notice.Snapshot, disk.FirstOrDefault(set => set.Index == notice.Snapshot.Index)));
        if (removed > 0)
        {
            SyncSpellOverwriteList();
        }
    }

    private void ApplyRestoredSpellSet(SpellOverwriteNotice notice, string writtenText)
    {
        if (_files.TryGetValue(notice.Path, out var cached))
        {
            WriteSnapshot(cached.Document, notice.Snapshot);
            if (cached.Document.Write() == writtenText)
            {
                cached.MarkSaved(writtenText);
            }
        }

        if (_sourceCharacter is not null
            && SamePath(_sourceCharacter.Path, notice.Path)
            && !ReferenceEquals(_sourceCharacter, cached))
        {
            WriteSnapshot(_sourceCharacter.Document, notice.Snapshot);
        }

        if (_sourceCharacter is null || !SamePath(_sourceCharacter.Path, notice.Path))
        {
            return;
        }

        SpellRows.FirstOrDefault(row => row.Index == notice.Snapshot.Index)?.Load(notice.Snapshot);
    }

    private static void WriteSnapshot(IniDocument document, SpellGemSet snapshot)
    {
        var section = document.Find("SpellLoadouts");
        if (section is null)
        {
            section = new IniSection("SpellLoadouts");
            document.Sections.Add(section);
        }

        SpellGems.WriteSet(section, snapshot);
    }

    private static SpellGemSet CopySet(SpellGemSet set)
    {
        var copy = new SpellGemSet(set.Index)
        {
            InUse = set.InUse,
            Name = set.Name,
        };
        Array.Copy(set.Slots, copy.Slots, Math.Min(set.Slots.Length, copy.Slots.Length));
        return copy;
    }

    private void SyncSpellOverwriteList()
    {
        var path = _sourceCharacter?.Path;
        var shown = path is null
            ? []
            : _spellOverwrites.Where(notice => SamePath(notice.Path, path)).ToList();
        var same = shown.Count == SpellOverwrites.Count;
        if (same)
        {
            for (var index = 0; index < shown.Count; index++)
            {
                if (!ReferenceEquals(shown[index], SpellOverwrites[index]))
                {
                    same = false;
                    break;
                }
            }
        }

        if (!same)
        {
            SpellOverwrites.Clear();
            foreach (var notice in shown)
            {
                SpellOverwrites.Add(notice);
            }

            Raise(nameof(HasSpellOverwrites));
        }

        SpellOverwriteBanner = DescribeSpellOverwrites(_spellOverwrites);
        ShowSpellOverwriteBanner = _spellOverwrites.Count > 0 && !ShowSpells;
    }

    private void ClearSpellOverwrites()
    {
        if (_spellOverwrites.Count == 0 && SpellOverwrites.Count == 0)
        {
            ShowSpellOverwriteBanner = false;
            SpellOverwriteBanner = string.Empty;
            return;
        }

        _spellOverwrites.Clear();
        SpellOverwrites.Clear();
        Raise(nameof(HasSpellOverwrites));
        SpellOverwriteBanner = string.Empty;
        ShowSpellOverwriteBanner = false;
    }

    private static string DescribeSpellOverwrites(IReadOnlyList<SpellOverwriteNotice> notices)
    {
        if (notices.Count == 0)
        {
            return string.Empty;
        }

        var names = string.Join(" and ", notices.Select(notice => notice.Label));
        var restore = notices.Count == 1
            ? "Open Spell Loadouts to restore it."
            : "Open Spell Loadouts to restore only those sets.";
        return $"{names} may have been overwritten. {restore}";
    }
}
