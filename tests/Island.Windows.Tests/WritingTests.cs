using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Windowing;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>When the card has the keyboard, and that it always gives it back. The tests never take it from anyone.</summary>
[Collection("Windows")]
public partial class WritingTests
{
    private const uint MouseActivate = 0x21, Activate = 0x6;
    private const nint Someone = 4711;

    [Fact]
    public void A_click_into_a_text_brings_the_keyboard_and_escape_returns_it() => Run(() =>
    {
        using Desk desk = Open(out Log log);
        IslandHost card = desk.Details;
        Assert.Equal((false, OverlayWindow.MaNoActivate), (OverlayWindow.AllowsKeyboard(card.Handle), (int)Send(card, MouseActivate, 1, 0)));
        Press(desk.Open.MainButton);
        Assert.Empty(log.Taken); // Any other click leaves it where it is.
        TextBox box = desk.Open.Notes.AddInput;
        Press(box);
        Assert.Equal([card.Handle], log.Taken);
        Assert.True(card.HasKeyboard && OverlayWindow.AllowsKeyboard(card.Handle));
        Assert.NotEqual(OverlayWindow.MaNoActivate, (int)Send(card, MouseActivate, 1, 0));
        Press(box);
        Assert.Single(log.Taken);

        desk.Open.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
        Wait(desk.Applied.Settings.HoverCloseMs + 300);
        Assert.Equal(card.SurfaceId, desk.Windows.Expanded); // Someone types, so it stays open without the pointer.

        box.Text = "not added yet";
        desk.Open.Notes.NoteInput.Text = "typed";
        Type(box, Key.Escape);
        Assert.Equal([(card.Handle, Someone)], log.Given);
        Assert.Equal((false, false, "typed"), (card.HasKeyboard, OverlayWindow.AllowsKeyboard(card.Handle), desk.Notes.Book.Note));
        Assert.Null(desk.Windows.Expanded); // The pointer is elsewhere, so nothing holds it open.
        Assert.Equal(OverlayWindow.MaNoActivate, (int)Send(card, MouseActivate, 1, 0));
    });

    [Fact]
    public void Leaving_the_text_ends_it_and_going_to_another_window_keeps_the_keyboard_there() => Run(() =>
    {
        using Desk desk = Open(out Log log);
        TextBox box = desk.Open.Notes.AddInput;
        Press(box);
        box.Focus();
        desk.Open.Notes.NoteInput.Focus(); // From one text to the next.
        Wait(50);
        Assert.True(desk.Details.HasKeyboard);
        Keyboard.ClearFocus();
        Wait(50);
        Assert.Equal((false, 1), (desk.Details.HasKeyboard, log.Given.Count));

        ByHand(desk.Open);
        Click(desk.Open.NotesButton);
        Press(box);
        Send(desk.Details, Activate, 1, 0);
        Send(desk.Details, Activate, 0, 0); // The user clicked another window.
        Assert.Equal((false, false, 1), (desk.Details.HasKeyboard, OverlayWindow.AllowsKeyboard(desk.Details.Handle), log.Given.Count));
        Wait(desk.Applied.Settings.HoverCloseMs + 300);
        Assert.Null(desk.Windows.Expanded);
    });

    [Fact]
    public void Shortcut_opens_the_card_for_the_keyboard_and_closes_it() => Run(() =>
    {
        using Desk desk = Open(out Log log);
        desk.Windows.CollapseAll();
        Assert.True(desk.Windows.ToggleForKeyboard(desk.Details.SurfaceId));
        Assert.Equal((desk.Details.SurfaceId, true), (desk.Windows.Expanded, desk.Details.HasKeyboard));
        Assert.Same(desk.Open.MainButton, Keyboard.FocusedElement);
        Click(desk.Open.NotesButton);
        Wait(50);
        Assert.True(desk.Details.HasKeyboard); // For everything on it, not only one text.
        Assert.True(desk.Windows.ToggleForKeyboard(desk.Counts.SurfaceId)); // On another display.
        Assert.Equal((false, true, desk.Counts.SurfaceId), (desk.Details.HasKeyboard, desk.Counts.HasKeyboard, desk.Windows.Expanded));
        Type(desk.Closed.MainButton, Key.Escape);
        Assert.Equal((null, false, 2), (desk.Windows.Expanded, desk.Counts.HasKeyboard, log.Given.Count));
        Assert.True(desk.Windows.ToggleForKeyboard(desk.Counts.SurfaceId) && desk.Windows.ToggleForKeyboard(desk.Counts.SurfaceId));
        Assert.Null(desk.Windows.Expanded);

        (Core.Displays.Topology topology, IslandSettings settings) = desk.Applied;
        desk.Windows.Apply(topology, settings with { Shape = IslandShape.TaskStrip });
        Assert.False(desk.Windows.ToggleForKeyboard(desk.Details.SurfaceId)); // The Tasks window takes its place.
        Assert.Null(desk.Windows.Expanded);
    });

    [Fact]
    public void Lock_and_refusal_leave_no_card_behind_that_holds_the_keyboard() => Run(() =>
    {
        using Desk desk = Open(out Log log);
        log.Refuses = true;
        Press(desk.Open.Notes.NoteInput);
        Assert.Equal((false, false), (desk.Details.HasKeyboard, OverlayWindow.AllowsKeyboard(desk.Details.Handle)));
        log.Refuses = false;
        Press(desk.Open.Notes.NoteInput);
        desk.Open.Notes.NoteInput.Text = "before the lock";
        desk.Windows.SetLocked(true);
        Assert.Equal((false, 1, "before the lock", ""), (desk.Details.HasKeyboard, log.Given.Count, desk.Notes.Book.Note, desk.Open.Notes.NoteInput.Text));
        desk.Windows.SetLocked(false);
    });

    [Fact]
    public void New_reminder_asks_for_the_keyboard_and_saving_returns_it() => Run(() =>
    {
        using Desk desk = Open(out Log log);
        desk.Time.Apply(true);
        desk.Windows.Refresh();
        Click(desk.Open.TimeButton);
        Click(desk.Open.Time.NewButton);
        Assert.True(desk.Details.HasKeyboard);
        Assert.Same(desk.Open.Time.Form.WhatInput, Keyboard.FocusedElement);
        desk.Open.Time.Form.WhatInput.Text = "Water the plants";
        Enter(desk.Open.Time.Form.WhatInput);
        Assert.Equal((false, 1, 1), (desk.Details.HasKeyboard, log.Given.Count, desk.Open.Time.RowCount));
        Assert.Equal(desk.Details.SurfaceId, desk.Windows.Expanded); // The new row can be seen for a moment.
    });

    [Fact]
    public void Half_a_reminder_disappears_when_others_can_see_the_display() => Run(() =>
    {
        using Desk desk = Open(out Log log);
        desk.Time.Apply(true);
        desk.Windows.Refresh();
        Click(desk.Open.TimeButton);
        Click(desk.Open.Time.NewButton);
        ReminderForm form = desk.Open.Time.Form;
        form.WhatInput.Text = "secret-plan";
        desk.Windows.SetRedacted(true); // Windows shows the same picture on another screen.
        Assert.DoesNotContain("secret", Words(desk.Open));
        Assert.Equal((false, false, 1), (form.IsOpen, desk.Details.HasKeyboard, log.Given.Count));
        if (desk.Open.Time.NewButton.IsVisible)
        {
            Click(desk.Open.Time.NewButton);
            Assert.Equal(string.Empty, form.WhatInput.Text);
        }
    });

    [Fact]
    public void Plus_starts_writing_and_then_adds() => Run(() =>
    {
        using Desk desk = Open(out Log log);
        NotesView page = desk.Open.Notes;
        Click(page.AddButton);
        Assert.Single(log.Taken);
        Assert.Same(page.AddInput, Keyboard.FocusedElement);
        page.AddInput.Text = "one thing";
        Click(page.AddButton);
        Assert.Equal(("one thing", ""), (desk.Notes.Book.Items[0].Text, page.AddInput.Text));
        Assert.True(desk.Details.HasKeyboard); // Ready for the next one.
    });

    /// <summary>The notes page of the first display is open.</summary>
    private static Desk Open(out Log log)
    {
        var desk = new Desk(styled: true);
        var seen = new Log();
        IslandHost.KeyboardAccess = (
            hwnd =>
            {
                if (seen.Refuses)
                {
                    return null;
                }

                seen.Taken.Add(hwnd);
                return Someone;
            },
            (from, to) => seen.Given.Add((from, to)));
        desk.Notes.Apply(true);
        ByHand(desk.Open);
        Click(desk.Open.NotesButton);
        Settle(desk);
        log = seen;
        return desk;
    }

    /// <summary>As a click on the small island does it.</summary>
    private static void ByHand(IslandWindow small) =>
        small.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });

    private static void Press(UIElement on) =>
        on.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });

    private static void Type(UIElement on, Key key) => on.RaiseEvent(
        new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    internal static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static nint Send(IslandHost host, uint message, nint wParam, nint lParam) => SendMessage(host.Handle, message, wParam, lParam);

    /// <summary>What Windows says when the window gets the keyboard. It does not really get it.</summary>
    internal static void TellActive(nint window) => SendMessage(window, Activate, 1, 0);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint hwnd, uint message, nint wParam, nint lParam);

    private sealed class Log
    {
        public List<nint> Taken { get; } = [];

        public List<(nint From, nint To)> Given { get; } = [];

        public bool Refuses { get; set; }
    }
}
