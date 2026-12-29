// SPDX-License-Identifier: MIT
using Kiln;
using RefinedBodies.Figure;

namespace RefinedBodies.Editor;

/// <summary>One worker, one pending drawing. A new visit gets a fresh job even for an identical figure.</summary>
internal sealed class Easel(FigureBook book, Action<Easel.Job, TabPictures> done, Action<Exception> failed)
{
    internal sealed record Job(Where Where, BodyType Body, Color Skin, BodyShape Shape, int Page);

    private readonly object _gate = new();
    private readonly FigurePainter _painter = new();
    private Job? _next, _wanted;
    private Task? _worker;
    private bool _stopped;
    private (Where Where, BodyType Body, Color Skin) _portraitsOf;
    private IReadOnlyList<EditorImage> _portraits = [];

    public void Draw(TabState state)
    {
        var job = new Job(state.Where, state.Body, state.Skin, state.Shape, state.Page);
        lock (_gate)
        {
            if (_stopped || job == _wanted) return;
            _next = _wanted = job;
            Monitor.PulseAll(_gate);
            _worker ??= Task.Run(Work);
        }
    }

    public bool Current(Job job, int waitMs = 0)
    {
        lock (_gate)
        {
            if (waitMs > 0 && ReferenceEquals(job, _wanted)) Monitor.Wait(_gate, waitMs);
            return ReferenceEquals(job, _wanted);
        }
    }

    public void Forget()
    {
        lock (_gate)
        {
            _next = _wanted = null;
            Monitor.PulseAll(_gate);
        }
    }

    public void Stop()
    {
        Task? worker;
        lock (_gate)
        {
            _stopped = true;
            Forget();
            worker = _worker;
        }
        // No game thread work is queued by Paint. Wake the upload delay and drain the last drawing before unloading.
        worker?.GetAwaiter().GetResult();
        _portraits = [];
    }

    private void Work()
    {
        while (true)
        {
            Job job;
            lock (_gate)
            {
                if (_next is not { } next)
                {
                    _worker = null;
                    return;
                }
                job = next;
                _next = null;
            }
            try
            {
                if (Paint(job) is { } pictures && Current(job)) done(job, pictures);
            }
            catch (Exception e)
            {
                if (Current(job)) failed(e);
            }
        }
    }

    private TabPictures? Paint(Job job)
    {
        var mesh = BodyMesh.Of(job.Body);
        if (job.Page == 0 && (_portraits.Count == 0 || _portraitsOf != (job.Where, job.Body, job.Skin)))
        {
            var (w, h) = FigureTab.PictureSize(job.Where, book.Picks.Count);
            var picks = new List<EditorImage>();
            foreach (var pick in book.Picks)
            {
                if (!Current(job)) return null;
                var sizes = BodyJoints.Sizes(book.With(BodyShape.Normal, pick.For(job.Body)));
                picks.Add(EditorImage.FromRgba(w * 2, h * 2, _painter.Paint(mesh, sizes, job.Skin, "portrait", w * 2, h * 2)[0]));
            }
            _portraits = picks;
            _portraitsOf = (job.Where, job.Body, job.Skin);
        }

        var (width, height) = FigureTab.PictureSize(job.Where, 3);
        width = width * 5 / 4;
        height = height * 5 / 4;
        var view = job.Page == 0 ? "whole" : book.Pages[job.Page - 1].View;
        var views = _painter.Paint(mesh, BodyJoints.Sizes(job.Shape), job.Skin, view, width, height);
        return new TabPictures([.. views.Select(bytes => EditorImage.FromRgba(width, height, bytes))], job.Page == 0 ? _portraits : []);
    }
}
