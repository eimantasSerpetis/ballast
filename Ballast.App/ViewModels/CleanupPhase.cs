namespace Ballast.App.ViewModels;

/// <summary>Where the queue tab is in the cleanup flow.</summary>
public enum CleanupPhase
{
    Ready,
    Review,
    Deleting,
    Done,
}
