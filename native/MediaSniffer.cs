using System.Collections.Generic;

namespace Twui
{
    // One downloadable media item of a tweet.
    // Filled by the in-page media sniffer
    // (assets/media-sniff.js), which watches the
    // page's own API responses — video file URLs
    // never appear in the DOM (MSE/blob playback),
    // so that is how the download feature learns
    // them — and posted to the host as maps.
    internal sealed class MediaItem
    {
        public string Url;
        public string Ext;      // ".jpg", ".mp4"
        public bool IsVideo;
    }

    internal sealed class TweetMedia
    {
        public string AuthorId;
        // Set when the entry came from the
        // syndication endpoint, which reports the
        // screen name directly.
        public string AuthorScreenName;
        public readonly List<MediaItem> Items =
            new List<MediaItem>();
    }
}
