using System;
using System.Collections.Generic;
using System.Windows;

namespace FrostyEditor.Tours
{
    // [Fork] one place that a guided tour shows, with what it says about it
    public class TourStop
    {
        public string Title;
        public string Text;

        // what it was called in the Original layout
        public string Before;

        // something to try out, and whether that is done
        public string Try;
        public Func<bool> IsTried;

        // brings the place up, and puts away again what it had to open
        public Action Open;
        public Action Leave;

        // the parts to light up, all in the same window
        public Func<IEnumerable<FrameworkElement>> Find;

        // how long the place may take to show up
        public double Seconds = 4;
    }

    // [Fork] a guided tour through a part of the Editor
    public class Tour
    {
        public string Id;
        public string Title;
        public string About;
        public List<TourStop> Stops;
    }
}
