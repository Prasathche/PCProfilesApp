namespace PCProfilesApp.Models
{
    public class Profile
    {
        public string Name { get; set; } = string.Empty;
        public string RingtoneUri { get; set; } = string.Empty;
        public string RingtoneTitle { get; set; } = string.Empty;
        public string Ringtone { get; set; } = string.Empty;
        public int RingtoneVolume { get; set; }
        public int MediaVolume { get; set; }
        public int AlarmVolume { get; set; }
        public int NotificationVolume { get; set; }
        public double Brightness { get; set; } = -1;
        public bool IsBluetoothEnabled { get; set; }
        public bool IsWifiEnabled { get; set; }
        public bool IsLocationEnabled { get; set; }
        public bool IsDoNotDisturbEnabled { get; set; }
        public List<string> AppsToLaunch { get; set; } = new();
    }
}
