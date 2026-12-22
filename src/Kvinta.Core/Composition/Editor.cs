using Kvinta.Core.Theory;

namespace Kvinta.Core.Composition;

public sealed class Editor(Session initial)
{
    private const int HistoryLimit = 100;
    private readonly List<Session> _undo = [];
    private readonly List<Session> _redo = [];
    public Session Current { get; private set; } = initial.Validate();
    public bool CanUndo => _undo.Count != 0;
    public bool CanRedo => _redo.Count != 0;
    public event EventHandler? Changed;

    public void Apply(Session next)
    {
        if (next == Current) return;
        next.Validate();
        if (_undo.Count >= HistoryLimit) _undo.RemoveAt(0);
        _undo.Add(Current);
        _redo.Clear();
        Publish(next);
    }

    public void Open(Session document)
    {
        document.Validate();
        _undo.Clear();
        _redo.Clear();
        Publish(document);
    }

    public void Undo() => Restore(_undo, _redo);
    public void Redo() => Restore(_redo, _undo);

    private void Restore(List<Session> from, List<Session> to)
    {
        if (from.Count == 0) return;
        var previous = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(Current);
        Publish(previous);
    }

    private void Publish(Session next)
    {
        Current = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Select(int index)
    {
        if (Current.Selected != index)
            Publish((Current with { Selected = index }).Validate());
    }

    public void Add(Chord chord, int? beats = null) => Apply(Current.Append(chord, beats));

    public void Replace(int index, Step step) =>
        Apply(Current with { Steps = Current.Steps.SetItem(index, step), Selected = index });

    public void Duplicate(int index) => Apply(Current with
    {
        Steps = Current.Steps.Insert(index + 1, Current.Steps[index]),
        Selected = index + 1
    });

    public void Remove(int index) => Apply(Current with
    {
        Steps = Current.Steps.RemoveAt(index),
        Selected = Math.Min(index, Current.Steps.Length - 2)
    });

    public void Move(int from, int to)
    {
        if (from == to) return;
        var steps = Current.Steps;
        Apply(Current with { Steps = steps.RemoveAt(from).Insert(to, steps[from]), Selected = to });
    }

    public void Clear()
    {
        if (!Current.Steps.IsEmpty) Apply(Current with { Steps = [], Selected = -1 });
    }
}
