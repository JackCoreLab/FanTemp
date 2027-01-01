// SPDX-License-Identifier: GPL-3.0-only
using System.ComponentModel;

namespace FanTemp.src.SystemServices;

// A browser's rendering process can be a direct child of the window owner.
// Only inspect parentage when the focused window has no Presents of its own.
internal sealed class FpsRenderers
{
    private readonly HashSet<int> _children = [];
    private int _parent;
    private long _nextCheck;

    internal HashSet<int> ForWindow(int parent, long now)
    {
        if (_parent == parent && now < _nextCheck) return _children;
        _parent = parent;
        _nextCheck = now + 5000;
        _children.Clear();
        string? owner = null;
        List<(int Pid, string Name)> candidates = [];
        try
        {
            foreach (var entry in ProcessSnapshot.Read())
            {
                if (entry.Pid == parent) owner = entry.Name;
                else if (entry.Parent == parent) candidates.Add((entry.Pid, entry.Name));
            }
        }
        catch (Win32Exception) { return _children; }
        // Being launched by Explorer, Steam or a terminal is not a rendering relationship.
        foreach (var child in candidates)
            if (string.Equals(child.Name, owner, StringComparison.OrdinalIgnoreCase))
                _children.Add(child.Pid);
        return _children;
    }
}
