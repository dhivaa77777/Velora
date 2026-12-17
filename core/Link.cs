// Velora 6.8.8 - core/Link.cs: the LINK CONTRACT (step C of docs/HOME-WIFI-PLAN.md, section 1 and 1b).
// A "link" is one way a phone can reach this laptop: today the phone-hotspot door (PhoneServer), later the home Wi-Fi door (step F).
// The shared core (the Conductor, Beam, the pairings) only talks to this small contract and never asks which kind of link it is.
// Local only: nothing here opens a connection to anything; Wake/Rest only open or close the laptop's OWN listeners.
using System;

namespace SecureFolder
{
    /// <summary>Active = its door may be open on its network. Resting = its door is closed (nothing listens, nothing answers) but it stays
    /// linked to the shared core and still watches, locally and cheaply, whether its network is there. Off = the owner switched it off.</summary>
    internal enum LinkState { Active, Resting, Off }

    internal interface ILink
    {
        /// <summary>"hotspot" or "home" (fixed words, no names).</summary>
        string Id { get; }
        /// <summary>Plain words for the screen.</summary>
        string Label { get; }
        /// <summary>The owner's switch for this way (Settings). False = Off.</summary>
        bool Enabled { get; }
        /// <summary>The kind of network this link needs is there right now AND allowed (the network guard and the Wi-Fi rejector have already said yes).</summary>
        bool NetworkPresent { get; }
        /// <summary>Data is moving through this link right now (a running Beam batch), so closing it at once would cut it.</summary>
        bool Busy { get; }
        LinkState State { get; }
        /// <summary>Lets the door open again (it opens as soon as its network is there). Does nothing when already awake.</summary>
        void Wake();
        /// <summary>Closes the door: no listener is left. Connections that are open stay until EndLive. Does nothing when already resting.
        /// Returns a plain note when something was closed with it (an open pairing window), otherwise null.</summary>
        string Rest();
        /// <summary>Ends the connections that are still open on this link.</summary>
        void EndLive();
        /// <summary>Looks at the networks again (cheap, local: Windows' own list).</summary>
        void Refresh();
    }

    /// <summary>Today's phone-hotspot door behind the contract. While it is Active it behaves exactly as before; only Rest() adds something.</summary>
    internal sealed class HotspotLink : ILink
    {
        private readonly PhoneServer door;
        private readonly PhoneAccess access;
        private readonly Func<bool> busy;

        public HotspotLink(PhoneServer door, PhoneAccess access, Func<bool> busy)
        {
            this.door = door; this.access = access; this.busy = busy;
        }

        public string Id { get { return "hotspot"; } }
        public string Label { get { return "Phone hotspot"; } }
        public bool Enabled { get { return access.Enabled; } }
        public bool NetworkPresent { get { return door.NetworkPresent; } }
        public bool Busy { get { try { return busy != null && busy(); } catch (Exception ex) { Diag.Note("HotspotLink", ex); return false; } } }
        public LinkState State { get { return !access.Enabled ? LinkState.Off : door.Resting ? LinkState.Resting : LinkState.Active; } }

        public void Wake()
        {
            if (!door.Resting) return;
            door.SetResting(false);
            door.Refresh();
        }

        public string Rest()
        {
            if (door.Resting) return null;
            door.SetResting(true);
            bool pairing = access.ClosePairing();                 // a pairing window on a door that is going to rest cannot be used any more
            door.Refresh();
            return pairing ? "A pairing window on the phone-hotspot way was closed." : null;
        }

        public void EndLive() { door.CloseAllLive(); }
        public void Refresh() { door.Refresh(); }
    }
}
