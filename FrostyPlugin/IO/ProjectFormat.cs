using System.Collections.Generic;

namespace Frosty.Core.IO
{
    // One layout of the binary .fbproject file. Editors reused version numbers, so a version can have several.
    public sealed class ProjectFormat
    {
        public const uint Oldest = 9;
        public const uint Newest = 19;

        public uint Version { get; }
        public string Editor { get; }

        // mod page link after the description
        public bool HasLink { get; }
        // Dex resource name after the link, Dex data after the screenshots
        public bool HasDex { get; }
        // chunks list the superbundles they were added to
        public bool ChunkSuperBundles { get; }
        // chunks store first mip and h32 before the modified flag
        public bool ChunkMipFirst { get; }

        public bool HasUserData => Version >= 12;
        // bundle lists sit before the modified flag, ebx has a handler flag, chunks have a modified flag
        public bool HasBundleLists => Version >= 13;

        private ProjectFormat(uint version, string editor, bool link = false, bool dex = false, bool superBundles = false, bool mipFirst = false)
        {
            Version = version;
            Editor = editor;
            HasLink = link;
            HasDex = dex;
            ChunkSuperBundles = superBundles;
            ChunkMipFirst = mipFirst;
        }

        private const string Older = "an older Frosty Editor";
        private const string Frosty106 = "Frosty Editor 1.0.6";
        private const string Frosty107 = "Frosty Editor 1.0.7";
        private const string Veilguard = "the Veilguard Editor";
        private const string Current = "this Editor or the Veilguard Editor";

        // most likely writer first
        private static readonly ProjectFormat[] s_formats =
        {
            new ProjectFormat(9, Older),
            new ProjectFormat(10, Older),
            new ProjectFormat(11, Older),
            new ProjectFormat(12, Older),
            new ProjectFormat(13, Older),
            new ProjectFormat(14, Frosty106, mipFirst: true),
            new ProjectFormat(14, Frosty107, superBundles: true),
            new ProjectFormat(15, Frosty107, superBundles: true),
            new ProjectFormat(16, Frosty107, superBundles: true, mipFirst: true),
            new ProjectFormat(17, Veilguard, link: true, superBundles: true, mipFirst: true),
            new ProjectFormat(17, "the Dead Space and NFS Unbound Editor", superBundles: true, mipFirst: true),
            new ProjectFormat(18, Veilguard, link: true, dex: true, superBundles: true, mipFirst: true),
            new ProjectFormat(19, Current, link: true, dex: true, superBundles: true, mipFirst: true),
        };

        public static IReadOnlyList<ProjectFormat> All => s_formats;

        // what Frosty Editor 1.0.6 saves and opens
        public static ProjectFormat Frosty106Layout => s_formats[5];
        public static ProjectFormat NewestLayout => s_formats[s_formats.Length - 1];

        public static IEnumerable<ProjectFormat> For(uint version)
        {
            foreach (ProjectFormat format in s_formats)
            {
                if (format.Version == version)
                    yield return format;
            }
        }
    }
}
