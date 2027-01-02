using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Interface.Textures;

namespace GrabbySlappy;

/// <summary>A stamp to pick: one that comes with the marker, or (File) a picture of yours.</summary>
internal readonly record struct InkStamp(string Id, string Name, string? File);

/// <summary>The stamps there are: the ones that come with the marker, and the PNG pictures in your stamps folder, which is
/// where a saved drawing goes.</summary>
internal sealed class InkStampShelf {
    private const int Widest = 512;   // (dots: a bigger picture is read smaller)
    private const int Rgba = 28;      // (the card's number for red, green, blue, alpha, a byte each)

    private readonly ConcurrentDictionary<string, InkImage?> read = new();   // (null: being read, or it couldn't be)
    private (string Id, uint Colour, InkImage Image)? drawn;
    private List<InkStamp>? listed;
    private volatile bool stale;

    internal static string Folder => Path.Combine(PictureFiles.Folder, "Stamps");

    /// <summary>The last thing there is to say about saving. Null: nothing.</summary>
    internal string? Said { get; private set; }

    /// <summary>The marker's own, then yours, the newest first.</summary>
    internal IReadOnlyList<InkStamp> Stamps {
        get {
            if(listed == null || stale) List();
            return listed!;
        }
    }

    /// <summary>The folder looked at anew.</summary>
    internal void Look() {
        read.Clear();
        stale = true;
    }

    private void List() {
        stale = false;
        listed = InkStampArt.Ids.Select(id => new InkStamp(id, id, null)).ToList();
        try {
            if(Directory.Exists(Folder))
                foreach(var file in Directory.GetFiles(Folder, "*.png").OrderByDescending(File.GetLastWriteTimeUtc).Take(60))
                    listed.Add(new("file:" + Path.GetFileName(file), Path.GetFileNameWithoutExtension(file), file));
        } catch(Exception ex) { Log.Warning(ex, "[ink] the stamps folder can't be read"); }
    }

    /// <summary>A stamp's picture: one of the marker's own in <paramref name="colour"/>, one of yours as it is. Null: it's being
    /// read, or there's none.</summary>
    internal InkImage? Image(string id, uint colour) {
        foreach(var stamp in Stamps) {
            if(stamp.Id != id) continue;
            if(stamp.File is { } file) return Read(id, file);
            if(drawn is not { } had || had.Id != id || had.Colour != colour) drawn = (id, colour, InkStampArt.Render(id, colour));
            return drawn.Value.Image;
        }
        return null;
    }

    private InkImage? Read(string id, string file) {
        if(read.TryGetValue(id, out var image)) return image;
        read[id] = null;
        Background.Surely("ink stamp read", async () => {
            try {
                var wrap = await Textures.GetFromFileAbsolute(file).RentAsync(Background.Stopping).ConfigureAwait(false);
                var scale = Math.Min(1f, Widest / (float)Math.Max(wrap.Width, wrap.Height));
                var to = new TextureModificationArgs { DxgiFormat = Rgba, NewWidth = Math.Max(1, (int)(wrap.Width * scale)), NewHeight = Math.Max(1, (int)(wrap.Height * scale)) };
                // (it lets go of the picture itself: it's read as a frame's drawn, maybe after we're gone)
                var (spec, bytes) = await Readback.GetRawImageAsync(wrap, to).WaitAsync(Background.Stopping).ConfigureAwait(false);
                read[id] = InkImage.FromStraight(bytes, spec.Width, spec.Height, spec.Pitch);
            } catch(OperationCanceledException) when(Background.Stopping.IsCancellationRequested) { }
            catch(Exception ex) { Log.Warning(ex, "[ink] a stamp's picture can't be read"); }
        });
        return null;
    }

    /// <summary>A drawing saved as a stamp of yours. Null: there was nothing to save.</summary>
    internal void Keep(InkImage? image) {
        if(image == null) {
            Said = "Nothing there to save.";
            return;
        }
        var name = PictureFiles.NewName();
        var (pixels, width, height) = (image.Straight(), image.Width, image.Height);
        Said = "Saving...";
        Background.Surely("ink drawing saved", async () => {
            try {
                Directory.CreateDirectory(Folder);
                var wrap = await Textures.CreateFromRawAsync(RawImageSpecification.Rgba32(width, height), pixels, "ink drawing", Background.Stopping).ConfigureAwait(false);
                await Readback.SaveToFileAsync(wrap, PictureFiles.PngEncoder, Path.Combine(Folder, name)).WaitAsync(Background.Stopping).ConfigureAwait(false);
                Said = "Saved to your stamps (Pictures\\SlappyGrabby\\Stamps).";
                stale = true;
            } catch(OperationCanceledException) when(Background.Stopping.IsCancellationRequested) { }
            catch(Exception ex) {
                Log.Error(ex, "[ink] saving a drawing");
                Said = "Couldn't save: " + ex.GetBaseException().Message;
            }
        });
    }
}
