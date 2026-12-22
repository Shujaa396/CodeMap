namespace CodeMap.Models;

public sealed record AnalysisProgress(string Message, int Completed, int Total)
{
    public double PercentComplete => Total == 0 ? 0 : (double)Completed / Total * 100;
}
