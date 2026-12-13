namespace LunaGilTracker.Core.Ui;

/// <summary>
/// Holds a half-typed value per field until the field settles, so the edit is applied once
/// (on Enter, Tab or click-away) and not on every keystroke. Pure state: the caller reports
/// what the field did this frame.
/// </summary>
/// <typeparam name="T">The value type of the field.</typeparam>
public sealed class PendingEdit<T>
{
    private readonly Dictionary<string, T> _pending = new();

    /// <summary>Returns the value to show in the field: the pending edit if there is one, otherwise the stored value.</summary>
    /// <param name="id">The field's unique id.</param>
    /// <param name="stored">The stored value.</param>
    /// <returns>The value to hand to the field.</returns>
    public T Read(string id, T stored) => _pending.TryGetValue(id, out var p) ? p : stored;

    /// <summary>Reports one frame of a field and says whether an edit is now due to be applied.</summary>
    /// <param name="id">The field's unique id.</param>
    /// <param name="stored">The stored value.</param>
    /// <param name="value">The value the field now holds.</param>
    /// <param name="changed">True when the field reported a change this frame.</param>
    /// <param name="active">True while the field has focus.</param>
    /// <param name="deactivatedAfterEdit">True on the frame the field lost focus after being edited.</param>
    /// <param name="cancelled">True when the user pressed Escape on that frame.</param>
    /// <param name="commit">The value to apply when this returns true.</param>
    /// <returns>True exactly once per finished edit whose value differs from the stored one.</returns>
    public bool Update(string id, T stored, T value, bool changed, bool active, bool deactivatedAfterEdit, bool cancelled, out T commit)
    {
        commit = stored;
        if (changed)
        {
            _pending[id] = value;
        }

        if (deactivatedAfterEdit && cancelled)
        {
            _pending.Remove(id);
            return false;
        }

        if (deactivatedAfterEdit || (changed && !active))
        {
            if (_pending.Remove(id, out var done) && !EqualityComparer<T>.Default.Equals(done, stored))
            {
                commit = done;
                return true;
            }

            return false;
        }

        if (!active)
        {
            _pending.Remove(id);
        }

        return false;
    }
}
