using System.Linq;

namespace Frosty.Core
{
    // [DAI fix] hidden text as tall as the most lines the Detailed progress view has shown, so its window never shrinks
    public class DetailsSizer
    {
        private int lines;

        public string Text { get; private set; } = "";

        public bool Grow(string details)
        {
            int count = string.IsNullOrEmpty(details) ? 0 : details.Count(c => c == '\n') + 1;
            if (count <= lines)
                return false;

            lines = count;
            Text = string.Join("\n", Enumerable.Repeat("X", count));
            return true;
        }
    }
}
