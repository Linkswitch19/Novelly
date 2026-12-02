using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using VnEditor.UI.Scenes;
using VnEditor.UI.ViewModels;

namespace VnEditor.UI.Views.MainWindowPanels.Scenes;

/// <summary>
/// Gestisce il trascinamento delle scene nella vista Avalonia.
/// Traduce la posizione del puntatore in un punto di inserimento
/// e lascia al ViewModel la validazione e l'esecuzione del riordino.
/// </summary>
internal sealed class SceneListDragDrop
{
    /// <summary>Distanza minima in pixel di movimento del puntatore prima che inizi il trascinamento.</summary>
    private const double DragThreshold = 5;
    /// <summary>Altezza in pixel della fascia ai bordi del viewport in cui parte lo scorrimento automatico.</summary>
    private const double ScrollEdge = 24;

    /// <summary>Pixel di cui scorre la lista a ogni tick del timer durante il trascinamento.</summary>
    private const double ScrollStep = 16;

    /// <summary>Formato dati in-process con cui la richiesta di trascinamento viaggia nel drag and drop.</summary>
    private static readonly DataFormat<SceneDragRequest> SceneFormat =
        DataFormat.CreateInProcessFormat<SceneDragRequest>("novelly-scene");

    /// <summary>Lista delle scene su cui si trascina.</summary>
    private readonly ListBox _items;
    /// <summary>Livello in cui viene disegnato l'indicatore del punto di inserimento.</summary>
    private readonly Canvas _indicatorLayer;
    /// <summary>Linea che mostra dove verrà inserita la scena trascinata.</summary>
    private readonly Border _indicator;
    /// <summary>Timer che scorre la lista quando il puntatore è vicino al bordo superiore o inferiore.</summary>
    private readonly DispatcherTimer _scrollTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };

    /// <summary>Pressione sull'handle in attesa di superare la soglia di movimento; <c>null</c> se assente.</summary>
    private (PointerPressedEventArgs Event, SceneListItem Row, Point Start)? _pendingPress;
    /// <summary>Trascinamento in corso (pannello, richiesta, viewport e scroll viewer); <c>null</c> se assente.</summary>
    private (ScenesPanelViewModel Panel, SceneDragRequest Request, ScrollContentPresenter Viewport, ScrollViewer ScrollViewer)? _drag;

    /// <summary>Ultima posizione del puntatore durante il trascinamento, relativa al viewport.</summary>
    private Point _dragPosition;
    /// <summary>Direzione dello scorrimento automatico: -1 su, 1 giù, 0 fermo.</summary>
    private int _scrollDirection;

    /// <summary>
    /// Collega la gestione del trascinamento alla lista e registra gli handler di puntatore e drag and drop.
    /// </summary>
    /// <param name="items">Lista delle scene.</param>
    /// <param name="indicatorLayer">Canvas in cui posizionare l'indicatore.</param>
    /// <param name="indicator">Elemento grafico dell'indicatore di inserimento.</param>
    public SceneListDragDrop(ListBox items, Canvas indicatorLayer, Border indicator)
    {
        _items = items;
        _indicatorLayer = indicatorLayer;
        _indicator = indicator;

        _items.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        _items.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        _items.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        _items.PointerCaptureLost += OnPointerCaptureLost;
        _items.DetachedFromVisualTree += OnDetachedFromVisualTree;

        DragDrop.AddDragEnterHandler(_items, OnDragOver);
        DragDrop.AddDragOverHandler(_items, OnDragOver);
        DragDrop.AddDragLeaveHandler(_items, OnDragLeave);
        DragDrop.AddDropHandler(_items, OnDrop);

        _scrollTimer.Tick += OnScrollTick;
    }

    /// <summary>
    /// Intercetta la pressione sinistra su un handle di trascinamento e cattura il puntatore,
    /// in attesa che il movimento superi la soglia.
    /// </summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti della pressione del puntatore.</param>
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_pendingPress is not null || _drag is not null)
            return;

        if (e.Source is not Border handle || !handle.Classes.Contains("sceneDragHandle"))
            return;

        if (handle.DataContext is not SceneListItem row || _items.DataContext is not ScenesPanelViewModel { CanMoveScenes: true })
            return;

        PointerPoint point = e.GetCurrentPoint(_items);

        if (!point.Properties.IsLeftButtonPressed)
            return;

        e.Handled = true;
        e.Pointer.Capture(_items);
        _pendingPress = (e, row, point.Position);
    }

    /// <summary>
    /// Avvia il drag and drop quando il movimento supera la soglia, chiedendo al pannello
    /// la richiesta di spostamento; a fine trascinamento pulisce stato e cattura.
    /// </summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti del movimento del puntatore.</param>
    private async void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pendingPress is not { } press || !ReferenceEquals(press.Event.Pointer, e.Pointer))
            return;

        PointerPoint point = e.GetCurrentPoint(_items);

        if (!point.Properties.IsLeftButtonPressed)
        {
            CancelPendingPress();
            return;
        }

        Vector movement = point.Position - press.Start;

        if (Math.Abs(movement.X) < DragThreshold && Math.Abs(movement.Y) < DragThreshold)
            return;

        e.Handled = true;
        _pendingPress = null;

        try
        {
            ScrollContentPresenter? viewport = _items.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault();
            ScrollViewer? scrollViewer = viewport?.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault();

            if (_items.DataContext is not ScenesPanelViewModel panel || viewport is null || scrollViewer is null)
                return;

            SceneDragRequest? request = panel.BeginMove(press.Row);

            if (request is null)
                return;

            _drag = (panel, request, viewport, scrollViewer);

            DataTransfer data = new();
            data.Add(DataTransferItem.Create(SceneFormat, request));

            await DragDrop.DoDragDropAsync(press.Event, data, DragDropEffects.Move);
        }
        finally
        {
            _drag = null;
            ClearDropFeedback();
            ReleaseCapture(e.Pointer);
        }
    }

    /// <summary>Annulla la pressione in sospeso se il puntatore viene rilasciato prima di trascinare.</summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti del rilascio del puntatore.</param>
    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pendingPress is not { } press || !ReferenceEquals(press.Event.Pointer, e.Pointer))
            return;

        e.Handled = true;
        CancelPendingPress();
    }

    /// <summary>Scarta la pressione in sospeso se la cattura del puntatore passa a un altro elemento.</summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti della perdita di cattura.</param>
    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_pendingPress is { } press && !ReferenceEquals(press.Event.Pointer.Captured, _items))
            _pendingPress = null;
    }

    /// <summary>Pulisce pressione in sospeso e feedback quando la lista esce dall'albero visuale.</summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti dell'evento.</param>
    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        CancelPendingPress();
        ClearDropFeedback();
    }

    /// <summary>Annulla la pressione in sospeso e rilascia la cattura del puntatore.</summary>
    private void CancelPendingPress()
    {
        if (_pendingPress is not { } press)
            return;

        _pendingPress = null;
        ReleaseCapture(press.Event.Pointer);
    }

    /// <summary>Rilascia la cattura del puntatore se è ancora sulla lista.</summary>
    /// <param name="pointer">Puntatore da rilasciare.</param>
    private void ReleaseCapture(IPointer pointer)
    {
        if (ReferenceEquals(pointer.Captured, _items))
            pointer.Capture(null);
    }

    /// <summary>
    /// Indica se il drag appartiene a questa lista: trascinamento attivo,
    /// stesso pannello e stessa richiesta trasportata dai dati.
    /// </summary>
    /// <param name="e">Argomenti dell'evento di drag.</param>
    /// <returns><c>true</c> se il trascinamento è proprio di questa lista.</returns>
    private bool IsOwnDrag(DragEventArgs e)
    {
        return _drag is { } drag
            && ReferenceEquals(drag.Panel, _items.DataContext)
            && ReferenceEquals(drag.Request, e.DataTransfer.TryGetValue(SceneFormat));
    }

    /// <summary>
    /// Durante il trascinamento aggiorna scorrimento automatico, indicatore ed effetto del drop;
    /// l'effetto è <c>Move</c> solo se la posizione è valida.
    /// </summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti dell'evento di drag.</param>
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.None;

        if (_drag is not { } drag || !IsOwnDrag(e))
        {
            ClearDropFeedback();
            return;
        }

        e.Handled = true;
        _dragPosition = e.GetPosition(drag.Viewport);

        if (!new Rect(drag.Viewport.Bounds.Size).Contains(_dragPosition))
        {
            ClearDropFeedback();
            return;
        }

        UpdateScrollDirection(drag.Viewport.Bounds.Height);

        if (UpdateIndicator(_dragPosition))
            e.DragEffects = DragDropEffects.Move;
    }

    /// <summary>Rimuove il feedback visivo quando il trascinamento esce dalla lista.</summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti dell'evento di drag.</param>
    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        ClearDropFeedback();
    }

    /// <summary>
    /// Gestisce il rilascio: calcola l'indice di inserimento e chiede al pannello di eseguire lo spostamento.
    /// </summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti dell'evento di drop.</param>
    private void OnDrop(object? sender, DragEventArgs e)
    {
        ClearDropFeedback();
        e.DragEffects = DragDropEffects.None;

        if (_drag is not { } drag || !IsOwnDrag(e))
            return;

        e.Handled = true;
        Point position = e.GetPosition(drag.Viewport);

        if (TryGetInsertion(drag.Viewport, position, out int insertionIndex, out _)
            && drag.Panel.DropScene(drag.Request, insertionIndex))
        {
            e.DragEffects = DragDropEffects.Move;
        }
    }
    /// <summary>
    /// Calcola l'indice di inserimento e la coordinata Y della linea guida in base
    /// al bordo di riga più vicino alla posizione del puntatore.
    /// </summary>
    /// <param name="viewport">Viewport della lista, usato come sistema di coordinate.</param>
    /// <param name="position">Posizione del puntatore relativa al viewport.</param>
    /// <param name="insertionIndex">Indice di inserimento calcolato, o -1.</param>
    /// <param name="lineY">Coordinata Y della linea di inserimento nel viewport.</param>
    /// <returns><c>true</c> se è stato trovato un punto di inserimento.</returns>
    private bool TryGetInsertion(ScrollContentPresenter viewport, Point position, out int insertionIndex, out double lineY)
    {
        insertionIndex = -1;
        lineY = 0;

        if (!new Rect(viewport.Bounds.Size).Contains(position))
            return false;

        double closestDistance = double.PositiveInfinity;

        foreach (Control row in _items.GetRealizedContainers())
        {
            int rowIndex = _items.IndexFromContainer(row);

            if (rowIndex < 0 || row.TranslatePoint(default, viewport) is not Point origin)
                continue;

            double top = origin.Y;
            double bottom = top + row.Bounds.Height;

            if (bottom <= 0 || top >= viewport.Bounds.Height)
                continue;

            bool before = position.Y < top + row.Bounds.Height / 2;
            double edge = before ? top : bottom;
            double distance = Math.Abs(position.Y - edge);

            if (distance >= closestDistance)
                continue;

            closestDistance = distance;
            insertionIndex = before ? rowIndex : rowIndex + 1;
            lineY = edge;
        }

        return insertionIndex >= 0;
    }
    /// <summary>
    /// Mostra e posiziona l'indicatore di inserimento, solo se il pannello accetta il drop in quel punto.
    /// </summary>
    /// <param name="position">Posizione del puntatore relativa al viewport.</param>
    /// <returns><c>true</c> se l'indicatore è visibile, cioè il drop è consentito.</returns>
    private bool UpdateIndicator(Point position)
    {
        _indicator.IsVisible = false;

        if (_drag is not { } drag || !TryGetInsertion(drag.Viewport, position, out int insertionIndex, out double lineY))
            return false;

        if (!drag.Panel.CanDropScene(drag.Request, insertionIndex))
            return false;

        if (drag.Viewport.TranslatePoint(default, _indicatorLayer) is not Point origin)
            return false;

        double maxTop = Math.Max(0, drag.Viewport.Bounds.Height - _indicator.Height);
        double lineTop = Math.Clamp(lineY - _indicator.Height / 2, 0, maxTop);

        Canvas.SetLeft(_indicator, origin.X);
        Canvas.SetTop(_indicator, origin.Y + lineTop);
        _indicator.Width = drag.Viewport.Bounds.Width;
        _indicator.IsVisible = true;

        return true;
    }
    /// <summary>
    /// Imposta la direzione di scorrimento automatico in base alla vicinanza ai bordi
    /// e abilita o ferma il timer di conseguenza.
    /// </summary>
    /// <param name="viewportHeight">Altezza del viewport.</param>
    private void UpdateScrollDirection(double viewportHeight)
    {
        double edge = Math.Min(ScrollEdge, viewportHeight / 3);
        _scrollDirection = 0;

        if (_dragPosition.Y < edge)
            _scrollDirection = -1;
        else if (_dragPosition.Y > viewportHeight - edge)
            _scrollDirection = 1;

        _scrollTimer.IsEnabled = _scrollDirection != 0;
    }
    /// <summary>
    /// A ogni tick scorre la lista nella direzione corrente e aggiorna l'indicatore;
    /// si ferma ai limiti o se il trascinamento non è più valido.
    /// </summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="e">Argomenti dell'evento.</param>
    private void OnScrollTick(object? sender, EventArgs e)
    {
        if (_drag is not { } drag || !ReferenceEquals(drag.Panel, _items.DataContext) || !drag.Panel.CanMoveScenes)
        {
            ClearDropFeedback();
            return;
        }

        UpdateIndicator(_dragPosition);

        ScrollViewer scrollViewer = drag.ScrollViewer;
        Vector offset = scrollViewer.Offset;
        double maxOffset = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
        double nextOffset = Math.Clamp(offset.Y + _scrollDirection * ScrollStep, 0, maxOffset);

        if (nextOffset == offset.Y)
        {
            _scrollTimer.Stop();
            return;
        }

        scrollViewer.Offset = new Vector(offset.X, nextOffset);
    }
    /// <summary>Ferma lo scorrimento automatico e nasconde l'indicatore di inserimento.</summary>
    private void ClearDropFeedback()
    {
        _scrollTimer.Stop();
        _indicator.IsVisible = false;
    }
}