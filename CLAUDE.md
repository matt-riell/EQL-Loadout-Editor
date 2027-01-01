- Run the publish and signing commands from the repository root.
- Compare a rebuild against the unsigned SHA-256, not the signed one, since signed hashes change every time.
- Include the statement "I agree to the Contributor Agreement." in pull requests.
- When changing the version to X.Y.Z, update all of these in the same commit:
  - `<Version>X.Y.Z</Version>` in `src\EqlLoadouts.App\EqlLoadouts.App.csproj`. Publish, the `artifacts\X.Y.Z` folder, and the hash use it.
  - `<AssemblyVersion>X.Y.*</AssemblyVersion>` in the same file. Visual Studio and `dotnet build` use it. Its major and minor must match `Version`.
  - Every version number in `README.md`: the zip name example, "Current version is", the `artifacts\X.Y.Z` folder, and the `Verify.ps1` path.
  - Then publish from the repository root and copy `artifacts\X.Y.Z\hash.txt` to `expected_hash.txt`.

## Working with the maintainer

- Make no edits while a design is being discussed. When the discussion ends, ask before changing anything and wait for a clear yes.
- Don't commit, push or open a pull request until asked.
- Never save an API key or other secret to disk, even encrypted. Prompt for it each time it is needed and keep it in memory only.

## Build and checks

- Refresh the item data on each build. A rebuild made only to check a code change can use `-SkipItemRefresh`, which needs no API key.
- After a code change, run all the tests, check the app in a separate test copy, publish, and compare the unsigned hash with one from a clean copy.

## Sorting

- Sort every list, dropdown and filter by default: text A to Z, numbers numerically, and mixed values in alphanumeric order, so "Bar 2" comes before "Bar 10".
- When a list isn't in the default order, add a code comment that says why and how it is sorted.
- "All" stays first in a filter, because it clears the filter.

## Exaltations

- Always suggest the highest rank available. III is the best.
- Suggest only what works for the loadout's classes. Leave the rest out instead of listing it with a warning.
- Leave out focuses that help none of the loadout's spells or repeat one already in use.
- Don't recommend procs for shields. They do nothing there.
- If an exaltation isn't in the export's augmentation list, assume it is still in its item and label it "may be available".
- Every loadout shares one inventory. Only the worn gear differs.
- The Slot filter doesn't offer "Unknown".

## Characters and loadouts

- Don't show alias names in the character or loadout dropdowns.
- Characters cap at level 55 but can use spells up to level 60, because power rank lowers a spell's effective level.
