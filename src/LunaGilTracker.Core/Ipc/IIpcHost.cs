namespace LunaGilTracker.Core.Ipc;

/// <summary>Where gates get registered; the plugin adapts it onto the game's IPC.</summary>
public interface IIpcHost
{
    /// <summary>Register a gate with no arguments.</summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The gate name.</param>
    /// <param name="handler">The handler.</param>
    void RegisterFunc<TResult>(string name, Func<TResult> handler);

    /// <summary>Register a gate with two arguments.</summary>
    /// <typeparam name="T1">First argument.</typeparam>
    /// <typeparam name="T2">Second argument.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The gate name.</param>
    /// <param name="handler">The handler.</param>
    void RegisterFunc<T1, T2, TResult>(string name, Func<T1, T2, TResult> handler);

    /// <summary>Register a gate with three arguments.</summary>
    /// <typeparam name="T1">First argument.</typeparam>
    /// <typeparam name="T2">Second argument.</typeparam>
    /// <typeparam name="T3">Third argument.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The gate name.</param>
    /// <param name="handler">The handler.</param>
    void RegisterFunc<T1, T2, T3, TResult>(string name, Func<T1, T2, T3, TResult> handler);

    /// <summary>Register a gate with four arguments.</summary>
    /// <typeparam name="T1">First argument.</typeparam>
    /// <typeparam name="T2">Second argument.</typeparam>
    /// <typeparam name="T3">Third argument.</typeparam>
    /// <typeparam name="T4">Fourth argument.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="name">The gate name.</param>
    /// <param name="handler">The handler.</param>
    void RegisterFunc<T1, T2, T3, T4, TResult>(string name, Func<T1, T2, T3, T4, TResult> handler);

    /// <summary>Remove a gate.</summary>
    /// <param name="name">The gate name.</param>
    void Unregister(string name);
}
