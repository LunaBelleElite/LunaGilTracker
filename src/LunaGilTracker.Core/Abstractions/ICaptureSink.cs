using LunaGilTracker.Core.Models;

namespace LunaGilTracker.Core.Abstractions;

/// <summary>Receives passive captures from game events. Never throws.</summary>
public interface ICaptureSink
{
    /// <summary>Queues an offerings event.</summary>
    /// <param name="offerings">The captured offerings.</param>
    void Enqueue(CapturedOfferings offerings);

    /// <summary>Queues a history event.</summary>
    /// <param name="history">The captured history.</param>
    void Enqueue(CapturedHistory history);
}
