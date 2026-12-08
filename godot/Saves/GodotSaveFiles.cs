#nullable enable
using System.IO;
using Otherwild.Sim.Campaigns;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Otherwild.Game.Saves;

/// <summary>
/// The saves on disk, in a folder under <c>user://</c> (P3d): the sim's paths are relative to it. A write goes to <c>.tmp</c> first; only once it's complete does it
/// replace the file, whose old copy waits as <c>.old</c> until the new one is in place. If the game stops between
/// the two renames, reading finds the <c>.old</c> copy.
/// </summary>
public sealed class GodotSaveFiles : ISaveFiles
{
    private readonly string _root;

    /// <param name="root">The save folder. The default, the user folder itself, keeps saves where they always were.</param>
    public GodotSaveFiles(string root = "user://")
    {
        _root = root.EndsWith('/') ? root : root + "/";
    }

    private string At(string path) => _root + path.TrimStart('/');

    public byte[]? Read(string path)
    {
        path = At(path);
        if (FileAccess.FileExists(path))
            return FileAccess.GetFileAsBytes(path);
        string old = path + ".old";
        return FileAccess.FileExists(old) ? FileAccess.GetFileAsBytes(old) : null;
    }

    public void Write(string path, byte[] data)
    {
        path = At(path);
        string folder = path.GetBaseDir();
        Error made = DirAccess.MakeDirRecursiveAbsolute(folder);
        if (made is not (Error.Ok or Error.AlreadyExists))
            throw new IOException($"Couldn't make {folder}: {made}.");

        string temp = path + ".tmp";
        using (FileAccess file = FileAccess.Open(temp, FileAccess.ModeFlags.Write)
            ?? throw new IOException($"Couldn't write {temp}: {FileAccess.GetOpenError()}."))
        {
            file.StoreBuffer(data);
            Error wrote = file.GetError();
            file.Close();
            if (wrote != Error.Ok)
                throw new IOException($"Couldn't write {temp}: {wrote}.");
        }

        string old = path + ".old";
        if (FileAccess.FileExists(path))
        {
            if (FileAccess.FileExists(old))
                DirAccess.RemoveAbsolute(old);
            Check(DirAccess.RenameAbsolute(path, old), path);
        }
        Check(DirAccess.RenameAbsolute(temp, path), path);
        if (FileAccess.FileExists(old))
            DirAccess.RemoveAbsolute(old);
    }

    public void Delete(string path)
    {
        path = At(path);
        foreach (string file in new[] { path, path + ".old", path + ".tmp" })
            if (FileAccess.FileExists(file))
                DirAccess.RemoveAbsolute(file);
    }

    public long? WrittenAt(string path)
    {
        path = At(path);
        if (FileAccess.FileExists(path))
            return (long)FileAccess.GetModifiedTime(path);
        string old = path + ".old";
        return FileAccess.FileExists(old) ? (long)FileAccess.GetModifiedTime(old) : null;
    }

    private static void Check(Error result, string path)
    {
        if (result != Error.Ok)
            throw new IOException($"Couldn't put {path} in place: {result}.");
    }
}
