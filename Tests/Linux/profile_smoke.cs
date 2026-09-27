#if LINUX
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SkiaSharp;
using Vocaluxe;
using Vocaluxe.Base;
using VocaluxeLib;
using VocaluxeLib.Draw;
using VocaluxeLib.Profile;

[NonParallelizable]
public sealed class ProfileSmoke
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    [Test]
    public void DefaultProfilesCanBeRepairedAndSaved()
    {
        var temporary = Directory.CreateTempSubdirectory("vocaluxe-profiles-");
        var originalProfileFolders = CConfig.ProfileFolders.ToArray();
        var originalAvatarFolders = CConfig.AvatarFolders.ToArray();
        var originalDrawing = CBase.Drawing;
        var originalProfiles = CBase.Profiles;
        var originalSettings = CBase.Settings;
        try
        {
            CheckProfiles(Path.Combine(TestContext.CurrentContext.TestDirectory, "LinuxProfiles"), temporary.FullName);
        }
        finally
        {
            CConfig.ProfileFolders.Clear();
            CConfig.ProfileFolders.AddRange(originalProfileFolders);
            CConfig.AvatarFolders.Clear();
            CConfig.AvatarFolders.AddRange(originalAvatarFolders);
            CBase.Drawing = originalDrawing;
            CBase.Profiles = originalProfiles;
            CBase.Settings = originalSettings;
            temporary.Delete(true);
        }
    }

    private static void CheckProfiles(string bundled, string root)
    {
        var profiles = Path.Combine(root, "Profiles");
        var fresh = Path.Combine(root, "fresh");
        CProgrammHelper.EnsureProfileFolderExists(bundled, fresh);
        Check(Directory.GetFiles(fresh, "*.xml").Length == 3, "Fresh install needs three default profiles");

        // Reproduce an existing folder left by the old port and a failed save.
        Directory.CreateDirectory(profiles);
        var failedSave = Path.Combine(profiles, "failed-save.xml");
        File.WriteAllText(failedSave, string.Empty);
        CProgrammHelper.EnsureProfileFolderExists(bundled, profiles);
        Check(File.ReadAllText(failedSave) == string.Empty, "Existing user file was overwritten");

        CBase.Drawing = new ImageLoader();
        CBase.Profiles = new CBprofiles();
        CBase.Settings = new CBsettings();
        CConfig.ProfileFolders.Clear();
        CConfig.ProfileFolders.Add(profiles);
        CConfig.AvatarFolders.Clear();
        CConfig.AvatarFolders.Add(bundled);
        CProfiles.Init();
        CProfiles.Update();
        var guests = CProfiles.GetProfiles();
        Check(guests.Length == 3, "Default profiles did not load");
        Check(guests.All(p => p.Avatar != null), "Guest avatar did not resolve");
        Check(guests.Select(p => p.Id).Distinct().Count() == 3, "Guests need unique IDs");
        Check(guests.Select(p => p.PlayerName).OrderBy(n => n).SequenceEqual(new[] { "Advanced", "Beginner", "Expert" }),
            "Original default profiles must be preserved");

        var id = CProfiles.NewProfile();
        CProfiles.SetPlayerName(id, "Linux Test");
        Check(CProfiles.GetAvatar(id) != null, "New profile needs an initial avatar");
        CProfiles.SaveProfiles();
        var saved = CProfiles.GetProfile(id).FilePath;
        var loaded = new CProfile();
        Check(loaded.LoadProfile(saved), "Saved profile could not be loaded");
        Check(loaded.Id == id && loaded.PlayerName == "Linux Test" && loaded.Avatar != null,
            "Profile data did not survive saving");

        // Saving must also work with no avatar assets available.
        loaded.Avatar = null;
        loaded.SaveProfile();
        Check(new CProfile().LoadProfile(saved), "Avatar-less profile did not round-trip");
        CProfiles.LoadProfiles();
        CProfiles.Update();
        Check(CProfiles.NumProfiles == 4, "Profiles did not survive reload");

        // Bootstrap must preserve edits and respect deliberate deletions.
        var contents = File.ReadAllText(saved);
        File.Delete(Path.Combine(profiles, "guest3.xml"));
        CProgrammHelper.EnsureProfileFolderExists(bundled, profiles);
        Check(!File.Exists(Path.Combine(profiles, "guest3.xml")), "Deleted guest was recreated");
        Check(File.ReadAllText(saved) == contents, "Saved profile was overwritten during bootstrap");
        Console.WriteLine("Profiles: fresh install, existing-folder repair, nested avatars, save/reload and missing-avatar checks passed");
    }

    // Decode actual avatar files without requiring an OpenGL display.
    sealed class ImageLoader : IDrawing
    {
        public CTextureRef AddTexture(string fileName)
        {
            using var bitmap = SKBitmap.Decode(fileName);
            return bitmap == null ? null : new CTextureRef(-1, new Size(bitmap.Width, bitmap.Height));
        }
        public CTextureRef EnqueueTexture(string fileName) { return AddTexture(fileName); }
        public void RemoveTexture(ref CTextureRef texture) { texture = null; }
        public void DrawTexture(CTextureRef t, SRectF r) { }
        public void DrawTexture(CTextureRef t, SRectF r, SColorF c, bool allMonitors = true) { }
        public void DrawTexture(CTextureRef t, SRectF r, SColorF c, SRectF b, bool mirrored = false, bool allMonitors = true) { }
        public void DrawTexture(CTextureRef t, SRectF b, EAspect a) { }
        public void DrawTexture(CTextureRef t, SRectF b, EAspect a, SColorF c) { }
        public void DrawTextureReflection(CTextureRef t, SRectF r, SColorF c, SRectF b, float space, float height, bool allMonitors = true) { }
        public void DrawRect(SColorF c, SRectF r, bool allMonitors = true) { }
        public void DrawRectReflection(SColorF c, SRectF r, float space, float height) { }
        public void PushTransform(float scale, float centerX, float centerY, float offsetY, float alpha) { }
        public void PopTransform() { }
    }
}
#endif
