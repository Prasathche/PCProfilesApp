using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;

namespace ReadProfiles
{
    public class Profile
    {
        public string Name { get; set; } = string.Empty;
        public string Ringtone { get; set; } = string.Empty;
        public string RingtoneUri { get; set; } = string.Empty;
        public string RingtoneTitle { get; set; } = string.Empty;
        public int MediaVolume { get; set; }
        public int AlarmVolume { get; set; }
        public int NotificationVolume { get; set; }
        public double Brightness { get; set; }
    }

    internal class Program
    {
        static int Main(string[] args)
        {
            string path;
            if (args.Length > 0)
            {
                path = args[0];
            }
            else
            {
                path = Path.Combine(Directory.GetCurrentDirectory(), "profiles.json");
            }

            if (!File.Exists(path))
            {
                Console.WriteLine($"profiles.json not found at: {path}");
                Console.WriteLine("Usage: dotnet run -- <path-to-profiles.json>");
                return 2;
            }

            try
            {
                var text = File.ReadAllText(path);
                var profiles = JsonSerializer.Deserialize<List<Profile>>(text);
                if (profiles == null || profiles.Count == 0)
                {
                    Console.WriteLine("No profiles found in file.");
                    return 0;
                }

                Console.WriteLine($"Found {profiles.Count} profiles in {path}:\n");
                foreach (var p in profiles)
                {
                    Console.WriteLine($"Name: {p.Name}");
                    Console.WriteLine($"  Ringtone (legacy): {p.Ringtone}");
                    Console.WriteLine($"  RingtoneUri: {p.RingtoneUri}");
                    Console.WriteLine($"  RingtoneTitle: {p.RingtoneTitle}");
                    Console.WriteLine($"  MediaVolume: {p.MediaVolume}, Alarm: {p.AlarmVolume}, Notification: {p.NotificationVolume}, Brightness: {p.Brightness}");
                    Console.WriteLine();
                }

                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error reading profiles.json: {ex}");
                return 1;
            }
        }
    }
}
