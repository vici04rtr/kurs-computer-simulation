using ScottPlot;

namespace DiscreteEventSimulation.Plotting
{
    /// <summary>
    /// Einheitliches Dark-Mode-Theme (Catppuccin Mocha) für alle ScottPlot-5-Diagramme,
    /// passend zum dunklen WPF-Fenster. Muss nach jedem Plot.Clear() erneut angewendet werden.
    /// </summary>
    public static class PlotTheme
    {
        public static readonly Color Figure = Color.FromHex("#181825");   // = Border-Hintergrund im Fenster
        public static readonly Color Data = Color.FromHex("#1E1E2E");
        public static readonly Color Text = Color.FromHex("#CDD6F4");
        public static readonly Color Grid = Color.FromHex("#313244");
        public static readonly Color LegendBackground = Color.FromHex("#11111B");
        public static readonly Color LegendOutline = Color.FromHex("#45475A");

        // Datenfarben mit hohem Kontrast auf dunklem Grund
        public static readonly Color Blue = Color.FromHex("#89B4FA");
        public static readonly Color Red = Color.FromHex("#F38BA8");
        public static readonly Color Green = Color.FromHex("#A6E3A1");
        public static readonly Color Yellow = Color.FromHex("#F9E2AF");
        public static readonly Color Peach = Color.FromHex("#FAB387");
        public static readonly Color Gray = Color.FromHex("#9399B2");

        public static void ApplyDark(Plot plot)
        {
            plot.FigureBackground.Color = Figure;
            plot.DataBackground.Color = Data;
            plot.Axes.Color(Text);                 // Achsenrahmen, Ticks, Tick-Labels, Achsentitel
            plot.Axes.Title.Label.ForeColor = Text;
            plot.Grid.MajorLineColor = Grid;

            plot.Legend.BackgroundColor = LegendBackground;
            plot.Legend.FontColor = Text;
            plot.Legend.OutlineColor = LegendOutline;
        }
    }
}
