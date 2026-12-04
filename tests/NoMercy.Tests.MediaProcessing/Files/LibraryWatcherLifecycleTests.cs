using Moq;
using NoMercy.Database.Models.Libraries;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.MediaProcessing.Files;
using NoMercy.Storage;
using NoMercy.Tests.MediaProcessing.EventHandlers;

namespace NoMercy.Tests.MediaProcessing.Files;

public class LibraryWatcherLifecycleTests : IDisposable
{
    private readonly List<string> _dirs = [];
    private readonly InMemoryEventBus _bus = new();
    private readonly LibraryWatcherEventHandler _handler;
    private readonly Mock<IStorageDriver> _driver = new();

    public LibraryWatcherLifecycleTests()
    {
        _driver.Setup(d => d.DirectoryExists(It.IsAny<string>())).Returns(true);
        _driver.Setup(d => d.GetFullPath(It.IsAny<string>())).Returns((string p) => p);
        LibraryFileWatcher.BindStorage(_driver.Object, OnlineRootStorage.Factory(_driver.Object));
        new FolderWatcher(_driver.Object).Dispose();
        _handler = new(_bus);
    }

    public void Dispose()
    {
        _handler.Dispose();
        new FolderWatcher(_driver.Object).Dispose();
        foreach (string dir in _dirs)
            Directory.Delete(dir, recursive: true);
    }

    private string MakeDir()
    {
        // Not Path.GetTempPath(): on Windows it sits under AppData, which LibraryFolderRules
        // refuses as a library folder, so the watcher would skip it.
        string dir = Path.Combine(
            AppContext.BaseDirectory,
            "nm-lw-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        _dirs.Add(dir);
        return dir;
    }

    private static Library MakeLibrary(params string[] paths)
    {
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "t",
            Realtime = true,
        };
        foreach (string path in paths)
        {
            Folder folder = new()
            {
                Id = Ulid.NewUlid(),
                DriverId = Ulid.NewUlid(),
                Path = path,
            };
            library.FolderLibraries.Add(
                new FolderLibrary(folder.Id, library.Id) { Folder = folder, Library = library }
            );
        }
        return library;
    }

    [Fact]
    public async Task LibraryDeleted_StopsTheWatcherOfThatLibrary()
    {
        Library library = MakeLibrary(MakeDir());
        LibraryFileWatcher.StartLibraryWatcher(library);
        int before = FolderWatcher.WatcherCount;

        await _bus.PublishAsync(
            new LibraryDeletedEvent { LibraryId = library.Id, LibraryName = library.Title }
        );

        Assert.Equal(1, before);
        Assert.Equal(0, FolderWatcher.WatcherCount);
    }

    [Fact]
    public async Task LibraryDeleted_KeepsAFolderAnotherLibraryStillUses()
    {
        string shared = MakeDir();
        Library deleted = MakeLibrary(shared);
        Library kept = MakeLibrary(shared);
        LibraryFileWatcher.StartLibraryWatcher(kept);
        LibraryFileWatcher.StartLibraryWatcher(deleted);

        await _bus.PublishAsync(
            new LibraryDeletedEvent { LibraryId = deleted.Id, LibraryName = deleted.Title }
        );

        Assert.Equal(1, FolderWatcher.WatcherCount);
        LibraryFileWatcher.StopLibraryWatcher(kept.Id);
        Assert.Equal(0, FolderWatcher.WatcherCount);
    }
}
