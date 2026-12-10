# Pending Rune answers

These are the answers the engine's old NoMercy reference pages gave (nomercy-rune, before the shop example).
No real Rune page answers them yet. Each folder is the spec for the page lane that builds it.
When the page exists, move its folder up one level and add the family to RunePageGoldenTests.

| Family | Files | The page that will answer it |
|---|---|---|
| home-slots | 10 | HomePageController (pages/home): its slots asked alone after a like, a remove, a delete and a scan |
| library-slots | 1 | LibraryPageController (pages/libraries/{libraryId}): the next part of the grid |
| album | 2 | An album page (music), with its unknown-id answer |
| tv | 6 | A show page with its Seasons and Similar slots, and the unknown-id answers |
| search | 4 | A search page: no text, hits, the Results slot, no hits |
| setup | 5 | The shell: the navigation for desktop, TV and music, and the translations table |
| playlist | 3 | A new playlist form and its write (empty name, good name) |
| like | 2 | The like write of a title (like and unlike) |
| delete-title | 1 | The delete write of a title, by a manager |
| remove-continue | 2 | The remove write of continue watching (one item, the last item) |
| plugin-radio | 4 | The Internet Radio plugin page (stations, the Stations slot, the manager view, an unknown plugin) |

The radio answers are page answers. tests/NoMercy.Tests.Api/Nm/fixtures/radio.plugin.json is the plugin
manifest (id, name, assembly): a different document with no shared field, so both stay, one copy each.
