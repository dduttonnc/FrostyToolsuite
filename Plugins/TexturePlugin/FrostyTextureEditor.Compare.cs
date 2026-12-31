using Frosty.Core;
using Frosty.Core.Controls;
using Frosty.Core.Screens;
using FrostySdk.IO;
using FrostySdk.Managers.Entries;
using FrostySdk.Resources;
using System;
using System.Windows;

namespace TexturePlugin
{
    // [Fork] Compare, the game's version of an edited texture next to yours
    public partial class FrostyTextureEditor
    {
        private const string CompareTipText = "The game's version next to yours, with a line to drag between them";

        private static DependencyProperty CompareProperty<T>(string name, T start, Action<FrostyTextureEditor> changed = null)
            => DependencyProperty.Register(name, typeof(T), typeof(FrostyTextureEditor), new FrameworkPropertyMetadata(start, (d, e) => changed?.Invoke((FrostyTextureEditor)d)));

        public static readonly DependencyProperty IsComparingProperty = CompareProperty("IsComparing", false, editor => editor.OnIsComparingChanged());
        public bool IsComparing { get => (bool)GetValue(IsComparingProperty); set => SetValue(IsComparingProperty, value); }

        public static readonly DependencyProperty CanCompareProperty = CompareProperty("CanCompare", false);
        public bool CanCompare { get => (bool)GetValue(CanCompareProperty); private set => SetValue(CanCompareProperty, value); }

        public static readonly DependencyProperty CompareTipProperty = CompareProperty("CompareTip", "");
        public string CompareTip { get => (string)GetValue(CompareTipProperty); private set => SetValue(CompareTipProperty, value); }

        public static readonly DependencyProperty GameInfoTextProperty = CompareProperty("GameInfoText", "");
        public string GameInfoText { get => (string)GetValue(GameInfoTextProperty); private set => SetValue(GameInfoTextProperty, value); }

        public static readonly DependencyProperty OwnInfoTextProperty = CompareProperty("OwnInfoText", "");
        public string OwnInfoText { get => (string)GetValue(OwnInfoTextProperty); private set => SetValue(OwnInfoTextProperty, value); }

        private bool startsComparing;

        public override void StartCompare()
        {
            startsComparing = true;
            UpdateCompare();
        }

        private void SetUpCompare()
        {
            if (m_renderer?.Screen is TextureScreen screen && GetTemplateChild("picture") is PictureView picture)
            {
                screen.SplitAt = (float)picture.PictureLine;
                picture.PictureLineChanged += (s, e) => screen.SplitAt = (float)picture.PictureLine;
                screen.GameTextureFailed = e => Dispatcher.BeginInvoke(new Action(() => StopComparing(e.Message)));
            }
            UpdateCompare();
        }

        private void UpdateCompare()
        {
            if (m_textureAsset == null)
                return;

            ResAssetEntry res = GetGameTexture();
            bool isNew = res == null || res.IsAdded;
            CanCompare = !isNew && IsPictureChanged(res);
            CompareTip = CanCompare ? CompareTipText : isNew ? "This texture is new, so the game has no version of it" : "Nothing is changed on this picture yet";
            if (!CanCompare)
                IsComparing = false;
            else if (IsComparing)
                OwnInfoText = Describe(m_textureAsset);

            if (!startsComparing || !(m_renderer?.Screen is TextureScreen))
                return;
            startsComparing = false;
            if (CanCompare)
                SetCurrentValue(IsComparingProperty, true);
        }

        // the resource that the game's version of this asset names
        private ResAssetEntry GetGameTexture()
        {
            if (!(AssetEntry is EbxAssetEntry entry) || entry.IsAdded)
                return null;
            if (!entry.HasModifiedData)
                return App.AssetManager.GetResEntry((ulong)((dynamic)RootObject).Resource);
            EbxAsset game = App.AssetManager.GetEbx(entry, getUnmodifiedData: true);
            return game == null ? null : App.AssetManager.GetResEntry((ulong)((dynamic)game.RootObject).Resource);
        }

        private bool IsPictureChanged(ResAssetEntry game)
        {
            return game.HasModifiedData || game.ResRid != (ulong)((dynamic)RootObject).Resource || App.AssetManager.GetChunkEntry(m_textureAsset.ChunkId)?.HasModifiedData == true;
        }

        private void OnIsComparingChanged()
        {
            if (!(m_renderer?.Screen is TextureScreen screen))
                return;

            Texture game = null;
            if (IsComparing)
            {
                try
                {
                    ResAssetEntry entry = GetGameTexture();
                    using (App.AssetManager.ReadOriginals())
                        game = entry == null ? null : App.AssetManager.GetResAs<Texture>(entry);
                }
                catch (Exception e)
                {
                    FrostySdk.DiagnosticLog.Detail("Compare: " + e);
                }
                if (game?.Data == null)
                {
                    StopComparing("its data is missing");
                    return;
                }
                GameInfoText = Describe(game);
                OwnInfoText = Describe(m_textureAsset);
            }
            screen.GameTexture = game;
        }

        private void StopComparing(string reason)
        {
            logger.LogWarning("The game's version of {0} can't be shown: {1}", AssetEntry.Name, reason);
            SetCurrentValue(IsComparingProperty, false);
        }
    }
}
