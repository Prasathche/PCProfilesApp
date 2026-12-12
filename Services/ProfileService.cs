using System.Text.Json;
using PCProfilesApp.Models;

namespace PCProfilesApp.Services
{
    public static class ProfileService
    {
        private static readonly string FilePath =
            Path.Combine(FileSystem.AppDataDirectory, "profiles.json");

        private static List<Profile>? _cachedProfiles;

        public static List<Profile> GetCachedProfiles()
        {
            return _cachedProfiles ?? new List<Profile>();
        }

        public static async Task<List<Profile>> LoadProfilesAsync()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    _cachedProfiles = new List<Profile>();
                    return _cachedProfiles;
                }

                await using var stream = File.OpenRead(FilePath);
                _cachedProfiles = await JsonSerializer.DeserializeAsync<List<Profile>>(stream)
                    ?? new List<Profile>();
            }
            catch (Exception)
            {
                _cachedProfiles = new List<Profile>();
            }

            return _cachedProfiles;
        }

        public static async Task SaveProfilesAsync(List<Profile> profiles)
        {
            Directory.CreateDirectory(FileSystem.AppDataDirectory);
            await using var stream = File.Create(FilePath);
            await JsonSerializer.SerializeAsync(stream, profiles);
            _cachedProfiles = new List<Profile>(profiles);
        }
    }
}
