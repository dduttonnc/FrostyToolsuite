using System;
using System.Windows.Interop;

namespace FrostyEditor.Scenery
{
    // a place in the window for pictures from the graphics card, each one replaces the last
    public class CardFrame
    {
        public D3DImage Image { get; } = new D3DImage();

        private MapCard card;
        private CardWindow.Picture shown;
        private int width, height;

        // the picture is gone after things like a locked screen
        public event Action Lost;

        public CardFrame()
        {
            Image.IsFrontBufferAvailableChanged += (s, e) =>
            {
                Drop();
                if (Image.IsFrontBufferAvailable)
                    Lost?.Invoke();
            };
        }

        public bool Show(MapCard.Page page)
        {
            bool isNew = shown == null || card != page.Card || width != page.Width || height != page.Height;
            card = page.Card;
            width = page.Width;
            height = page.Height;
            return card.Show(page, Image, ref shown, isNew);
        }

        // the image keeps what it shows
        public void Drop()
        {
            shown?.Dispose();
            shown = null;
        }

        public void Clear()
        {
            Drop();
            if (Image.PixelWidth == 0)
                return;
            Image.Lock();
            Image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, IntPtr.Zero);
            Image.Unlock();
        }
    }
}
