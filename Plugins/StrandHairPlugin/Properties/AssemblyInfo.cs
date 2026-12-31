using Frosty.Core.Attributes;
using FrostySdk;
using StrandHairPlugin;
using System.Runtime.InteropServices;
using System.Windows;

[assembly: ComVisible(false)]

[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

[assembly: Guid("5b0f6a52-3f0c-4c1e-9d0e-2a6cf1f0b7d4")]

[assembly: PluginDisplayName("Strand Hair")]
[assembly: PluginAuthor("dduttonnc")]
[assembly: PluginVersion("1.0.0.0")]

[assembly: PluginValidForProfile((int)ProfileVersion.DragonAgeTheVeilguard)]

[assembly: RegisterAssetDefinition("StrandHairAsset", typeof(StrandHairAssetDefinition))]
