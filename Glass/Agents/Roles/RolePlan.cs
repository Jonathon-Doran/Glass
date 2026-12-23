using Glass.Core;
using Glass.Core.Logging;
using Glass.Core.Signals;
using Glass.World;

namespace Glass.Agents.Roles;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// RolePlan
//
// Who holds which role.  For each character it holds one entry per role the character has been assessed for, and for
// each role it holds the assigned characters in a fixed order: A character keeps its place until it is unassigned, and
// a newly assigned character goes to the end.  It also holds the characters Glass sends no input to, and the
// characters that other characters do not act on.  Nothing here is stored in the database.  All state is guarded by
// one lock.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
public class RolePlan
{
    private const LogLevel defaultLoglevel = LogLevel.Trace;

    private readonly object _lock = new object();

    // Each character's entries, keyed by role.
    private readonly Dictionary<EntityId, Dictionary<CharacterRole, RoleEntry>> _entriesByCharacter =
        new Dictionary<EntityId, Dictionary<CharacterRole, RoleEntry>>();

    // The characters assigned to each role, in the order they are shown.
    private readonly Dictionary<CharacterRole, List<EntityId>> _assignedByRole =
        new Dictionary<CharacterRole, List<EntityId>>();

    // The characters Glass sends no input to.
    private readonly HashSet<EntityId> _unmanaged = new HashSet<EntityId>();


    // The characters that other characters do not heal, buff, or otherwise act on.
    private readonly HashSet<EntityId> _doNotTouch = new HashSet<EntityId>();

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RolePlan (constructor)
    //
    // Creates an empty plan: no entries, no assignments, and every character managed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public RolePlan()
    {
        DebugLog.Write(LogChannel.General, "RolePlan: created, empty.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // StoreFinding
    //
    // Stores the entry for one character in one role, replacing the entry held before.  An override on the entry held
    // before is copied to the new entry.  The assigned order of the role is not changed here.
    //
    // character:  The character the entry is for.
    // finding:    The entry to store.  Its Role selects which entry is replaced.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void StoreFinding(EntityId character, RoleEntry finding)
    {
        bool keptOverride = false;

        lock (_lock)
        {
            if (!_entriesByCharacter.TryGetValue(character, out Dictionary<CharacterRole, RoleEntry>? entries))
            {
                entries = new Dictionary<CharacterRole, RoleEntry>();
                _entriesByCharacter[character] = entries;
            }

            if (entries.TryGetValue(finding.Role, out RoleEntry? previous) && previous.Override.HasValue)
            {
                finding.Override = previous.Override;
                keptOverride = true;
            }

            entries[finding.Role] = finding;
        }

        DebugLog.Write(LogChannel.General, "RolePlan.StoreFinding: character " + character + ", role "
            + finding.Role.ToDisplayString() + ": candidate " + finding.IsCandidate + ", proposed " + finding.IsProposed
            + ", values '" + finding.ValueText + "', override kept " + keptOverride + ".", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // RemoveAbsent
    //
    // Discards the entries of every character that is not in a given set, together with any decision made on them.
    // The assigned order of the roles is not changed here.  The settings for sending input and for do not touch are
    // kept.
    //
    // present:  The characters whose entries are kept.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void RemoveAbsent(HashSet<EntityId> present)
    {
        List<EntityId> absent = new List<EntityId>();

        lock (_lock)
        {
            foreach (EntityId character in _entriesByCharacter.Keys)
            {
                if (!present.Contains(character))
                {
                    absent.Add(character);
                }
            }

            foreach (EntityId character in absent)
            {
                _entriesByCharacter.Remove(character);
            }
        }

        foreach (EntityId character in absent)
        {
            DebugLog.Write(LogChannel.General, "RolePlan.RemoveAbsent: character " + character
                + " is not present; entries discarded.", defaultLoglevel);
        }

        DebugLog.Write(LogChannel.General, "RolePlan.RemoveAbsent: " + absent.Count + " character(s) discarded, "
            + present.Count + " present.", defaultLoglevel);
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ApplyFindings
    //
    // Brings the assigned order of every role in line with the entries.  Publishes SignalRolePlanChanged when the order
    // of any role changed, and publishes nothing otherwise.  The signal is published after the lock is released.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void ApplyFindings()
    {
        bool changed = false;

        lock (_lock)
        {
            foreach (CharacterRole role in Enum.GetValues<CharacterRole>())
            {
                if (UpdateAssignedOrder(role))
                {
                    changed = true;
                }
            }
        }

        if (!changed)
        {
            DebugLog.Write(LogChannel.General, "RolePlan.ApplyFindings: no assignment changed, nothing published.",
                defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.General, "RolePlan.ApplyFindings: assignments changed, publishing SignalRolePlanChanged.",
            defaultLoglevel);
        GlassContext.SignalBus.Publish(new SignalRolePlanChanged(this));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetOverride
    //
    // Sets the user's decision for one character in one role, then brings the assigned order of that role in line.  An
    // entry is created when the character has none for the role.  Publishes SignalRolePlanChanged when the order of the
    // role changed, after the lock is released.
    //
    // character:  The character the decision is for.
    // role:       The role the decision is for.
    // choice:     True for assigned, false for not assigned, null for no decision.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetOverride(EntityId character, CharacterRole role, bool? choice)
    {
        bool changed = false;
        string choiceText = choice.HasValue ? choice.Value.ToString() : "none";

        lock (_lock)
        {
            if (!_entriesByCharacter.TryGetValue(character, out Dictionary<CharacterRole, RoleEntry>? entries))
            {
                entries = new Dictionary<CharacterRole, RoleEntry>();
                _entriesByCharacter[character] = entries;
            }

            if (!entries.TryGetValue(role, out RoleEntry? entry))
            {
                entry = new RoleEntry(role);
                entries[role] = entry;
                DebugLog.Write(LogChannel.General, "RolePlan.SetOverride: character " + character + ", role "
                    + role.ToDisplayString() + ": no entry held, created one.", defaultLoglevel);
            }

            entry.Override = choice;
            changed = UpdateAssignedOrder(role);
        }

        DebugLog.Write(LogChannel.General, "RolePlan.SetOverride: character " + character + ", role "
            + role.ToDisplayString() + ": override set to " + choiceText + ", order changed " + changed + ".",
            defaultLoglevel);

        if (!changed)
        {
            DebugLog.Write(LogChannel.General, "RolePlan.SetOverride: no assignment changed, nothing published.",
                defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.General, "RolePlan.SetOverride: publishing SignalRolePlanChanged.", defaultLoglevel);
        GlassContext.SignalBus.Publish(new SignalRolePlanChanged(this));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // ResetOverrides
    //
    // Clears the user's decision on every entry, then brings the assigned order of every role in line.  Publishes
    // SignalRolePlanChanged when the order of any role changed, after the lock is released.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void ResetOverrides()
    {
        bool changed = false;
        uint cleared = 0;

        lock (_lock)
        {
            foreach (KeyValuePair<EntityId, Dictionary<CharacterRole, RoleEntry>> pair in _entriesByCharacter)
            {
                foreach (RoleEntry entry in pair.Value.Values)
                {
                    if (entry.Override.HasValue)
                    {
                        entry.Override = null;
                        cleared++;
                        DebugLog.Write(LogChannel.General, "RolePlan.ResetOverrides: character " + pair.Key + ", role "
                            + entry.Role.ToDisplayString() + ": override cleared.", defaultLoglevel);
                    }
                }
            }

            foreach (CharacterRole role in Enum.GetValues<CharacterRole>())
            {
                if (UpdateAssignedOrder(role))
                {
                    changed = true;
                }
            }
        }

        DebugLog.Write(LogChannel.General, "RolePlan.ResetOverrides: " + cleared + " overrides cleared, order changed "
            + changed + ".", defaultLoglevel);

        if (!changed)
        {
            DebugLog.Write(LogChannel.General, "RolePlan.ResetOverrides: no assignment changed, nothing published.",
                defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.General, "RolePlan.ResetOverrides: publishing SignalRolePlanChanged.", defaultLoglevel);
        GlassContext.SignalBus.Publish(new SignalRolePlanChanged(this));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetAssigned
    //
    // Reads the characters assigned to one role, in their assigned order.
    //
    // role:     The role to read.
    // Returns:  A new list holding the assigned characters in order.  Empty when no character is assigned.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public List<EntityId> GetAssigned(CharacterRole role)
    {
        List<EntityId> assigned = new List<EntityId>();

        lock (_lock)
        {
            if (_assignedByRole.TryGetValue(role, out List<EntityId>? order))
            {
                assigned.AddRange(order);
            }
        }

        DebugLog.Write(LogChannel.General, "RolePlan.GetAssigned: " + role.ToDisplayString() + ": " + assigned.Count
            + " assigned.", defaultLoglevel);

        return assigned;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // GetEntries
    //
    // Reads the entries held for one character.
    //
    // character:  The character to read.
    // Returns:    A new dictionary of the character's entries, keyed by role.  The entries in it are the ones the plan
    //             holds, not copies.  Empty when the plan holds no entry for the character.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public Dictionary<CharacterRole, RoleEntry> GetEntries(EntityId character)
    {
        Dictionary<CharacterRole, RoleEntry> result = new Dictionary<CharacterRole, RoleEntry>();

        lock (_lock)
        {
            if (_entriesByCharacter.TryGetValue(character, out Dictionary<CharacterRole, RoleEntry>? entries))
            {
                foreach (KeyValuePair<CharacterRole, RoleEntry> pair in entries)
                {
                    result[pair.Key] = pair.Value;
                }
            }
        }

        DebugLog.Write(LogChannel.General, "RolePlan.GetEntries: character " + character + ": " + result.Count
            + " entries.", defaultLoglevel);

        return result;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetManaged
    //
    // Sets whether Glass may send input to one character.  A character that is not managed is sent no input.  Role
    // assignments are not changed.  Publishes SignalRolePlanChanged when the setting changed, after the lock is
    // released.
    //
    // character:  The character to set.
    // managed:    True when Glass may send input to the character, false when it may not.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetManaged(EntityId character, bool managed)
    {
        bool changed = false;

        lock (_lock)
        {
            if (managed)
            {
                changed = _unmanaged.Remove(character);
            }
            else
            {
                changed = _unmanaged.Add(character);
            }
        }

        DebugLog.Write(LogChannel.General, "RolePlan.SetManaged: character " + character + ": managed " + managed
            + ", changed " + changed + ".", defaultLoglevel);

        if (!changed)
        {
            DebugLog.Write(LogChannel.General, "RolePlan.SetManaged: setting already held, nothing published.",
                defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.General, "RolePlan.SetManaged: publishing SignalRolePlanChanged.", defaultLoglevel);
        GlassContext.SignalBus.Publish(new SignalRolePlanChanged(this));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsManaged
    //
    // Reads whether Glass may send input to one character.
    //
    // character:  The character to read.
    // Returns:    True when Glass may send input to the character, false when it may not.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool IsManaged(EntityId character)
    {
        bool managed;

        lock (_lock)
        {
            managed = !_unmanaged.Contains(character);
        }

        DebugLog.Write(LogChannel.General, "RolePlan.IsManaged: character " + character + ": managed " + managed + ".",
            defaultLoglevel);

        return managed;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // SetDoNotTouch
    //
    // Sets whether other characters may act on one character.  A character marked do not touch is not healed, buffed,
    // or otherwise acted on.  Role assignments are not changed.  Publishes SignalRolePlanChanged when the setting
    // changed, after the lock is released.
    //
    // character:   The character to set.
    // doNotTouch:  True when other characters may not act on the character, false when they may.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public void SetDoNotTouch(EntityId character, bool doNotTouch)
    {
        bool changed = false;

        lock (_lock)
        {
            if (doNotTouch)
            {
                changed = _doNotTouch.Add(character);
            }
            else
            {
                changed = _doNotTouch.Remove(character);
            }
        }

        DebugLog.Write(LogChannel.General, "RolePlan.SetDoNotTouch: character " + character + ": do not touch "
            + doNotTouch + ", changed " + changed + ".", defaultLoglevel);

        if (!changed)
        {
            DebugLog.Write(LogChannel.General, "RolePlan.SetDoNotTouch: setting already held, nothing published.",
                defaultLoglevel);
            return;
        }

        DebugLog.Write(LogChannel.General, "RolePlan.SetDoNotTouch: publishing SignalRolePlanChanged.", defaultLoglevel);
        GlassContext.SignalBus.Publish(new SignalRolePlanChanged(this));
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // IsDoNotTouch
    //
    // Reads whether one character is marked do not touch.
    //
    // character:  The character to read.
    // Returns:    True when other characters may not act on the character, false when they may.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    public bool IsDoNotTouch(EntityId character)
    {
        bool doNotTouch;

        lock (_lock)
        {
            doNotTouch = _doNotTouch.Contains(character);
        }

        DebugLog.Write(LogChannel.General, "RolePlan.IsDoNotTouch: character " + character + ": do not touch "
            + doNotTouch + ".", defaultLoglevel);

        return doNotTouch;
    }

    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    // UpdateAssignedOrder
    //
    // Brings the assigned order of one role in line with the entries.  A character that is no longer assigned is
    // removed.  A character that is still assigned keeps its place.  Newly assigned characters are added at the end,
    // the higher primary value first, then the higher secondary value.  The lock must be held.
    //
    // role:     The role to update.
    // Returns:  True when the order changed.
    //////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
    private bool UpdateAssignedOrder(CharacterRole role)
    {
        if (!_assignedByRole.TryGetValue(role, out List<EntityId>? order))
        {
            order = new List<EntityId>();
            _assignedByRole[role] = order;
        }

        bool changed = false;
        List<EntityId> kept = new List<EntityId>();

        foreach (EntityId character in order)
        {
            if (_entriesByCharacter.TryGetValue(character, out Dictionary<CharacterRole, RoleEntry>? entries)
                && entries.TryGetValue(role, out RoleEntry? entry)
                && entry.IsAssigned)
            {
                kept.Add(character);
            }
            else
            {
                changed = true;
                DebugLog.Write(LogChannel.General, "RolePlan.UpdateAssignedOrder: " + role.ToDisplayString()
                    + ": character " + character + " removed, no longer assigned.", defaultLoglevel);
            }
        }

        List<KeyValuePair<EntityId, RoleEntry>> added = new List<KeyValuePair<EntityId, RoleEntry>>();

        foreach (KeyValuePair<EntityId, Dictionary<CharacterRole, RoleEntry>> pair in _entriesByCharacter)
        {
            if (pair.Value.TryGetValue(role, out RoleEntry? candidate)
                && candidate.IsAssigned
                && !kept.Contains(pair.Key))
            {
                added.Add(new KeyValuePair<EntityId, RoleEntry>(pair.Key, candidate));
            }
        }

        added.Sort((KeyValuePair<EntityId, RoleEntry> first, KeyValuePair<EntityId, RoleEntry> second) =>
        {
            int result = second.Value.PrimaryValue.CompareTo(first.Value.PrimaryValue);
            if (result == 0)
            {
                result = second.Value.SecondaryValue.CompareTo(first.Value.SecondaryValue);
            }
            return result;
        });

        foreach (KeyValuePair<EntityId, RoleEntry> pair in added)
        {
            kept.Add(pair.Key);
            changed = true;
            DebugLog.Write(LogChannel.General, "RolePlan.UpdateAssignedOrder: " + role.ToDisplayString()
                + ": character " + pair.Key + " added at the end, values '" + pair.Value.ValueText + "'.",
                defaultLoglevel);
        }

        order.Clear();
        order.AddRange(kept);

        DebugLog.Write(LogChannel.General, "RolePlan.UpdateAssignedOrder: " + role.ToDisplayString() + ": "
            + order.Count + " assigned, changed " + changed + ".", defaultLoglevel);

        return changed;
    }
}