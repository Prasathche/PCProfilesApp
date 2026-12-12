using CommunityToolkit.Mvvm.Messaging.Messages;

namespace PCProfilesApp.Models
{
    public sealed class ProfilesChangedMessage : ValueChangedMessage<bool>
    {
        public ProfilesChangedMessage() : base(true)
        {
        }
    }

    public sealed class BluetoothStateChangedMessage : ValueChangedMessage<bool>
    {
        public BluetoothStateChangedMessage(bool enabled) : base(enabled)
        {
        }
    }
}
