using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using nbod3d.App.Graphics;
using nbod3d.App.ViewModels;

namespace nbod3d.App;

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Cursor _hiddenCursor;
    private readonly DispatcherTimer _viewportInputTimer;
    private readonly HashSet<Key> _pressedViewportKeys;
    private Border? _viewportHost;
    private SceneViewportControl? _sceneViewport;
    private IPointer? _capturedPointer;
    private Point _lastPointerPosition;
    private Boolean _isPanning;
    private Boolean _isDraggingSelection;
    private Boolean _viewportInputActive;
    private Boolean _isFlyLookActive;
    private Boolean _ignoreNextFlyLookMove;
    private Double _dragPlaneZ;

    public MainWindow()
    {
        _viewModel = new MainViewModel();
        _hiddenCursor = new Cursor(StandardCursorType.None);
        _viewportInputTimer = new DispatcherTimer();
        _pressedViewportKeys = new HashSet<Key>();
        DataContext = _viewModel;
        AvaloniaXamlLoader.Load(this);
        _viewportHost = this.FindControl<Border>("ViewportHost");
        _sceneViewport = this.FindControl<SceneViewportControl>("SceneViewport");
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.FocusRequested += OnFocusRequested;
        Opened += OnOpened;
        Closed += OnClosed;
        Deactivated += OnDeactivated;
        _viewportInputTimer.Interval = TimeSpan.FromMilliseconds(16.0);
        _viewportInputTimer.Tick += OnViewportInputTick;
        _viewportInputTimer.Start();
        Title = "nbod3d";
    }

    private void OnOpened(Object? sender, EventArgs e)
    {
        UpdateViewport();
        ActivateViewport();
        if (_sceneViewport is not null)
        {
            _sceneViewport.FocusSelectionOrScene(_viewModel.SceneCameraPreset);
        }
    }

    private void OnClosed(Object? sender, EventArgs e)
    {
        _viewportInputTimer.Stop();
        _hiddenCursor.Dispose();
    }

    private void OnDeactivated(Object? sender, EventArgs e)
    {
        if (_isFlyLookActive)
        {
            ExitFlyLook();
        }
    }

    private void OnViewModelPropertyChanged(Object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Snapshot)
            || e.PropertyName == nameof(MainViewModel.RenderOptions))
        {
            UpdateViewport();
        }
    }

    private void OnFocusRequested(Object? sender, EventArgs e)
    {
        ActivateViewport();
        if (_sceneViewport is not null)
        {
            _sceneViewport.FocusSelectionOrScene(_viewModel.SceneCameraPreset);
        }
    }

    private void UpdateViewport()
    {
        if (_sceneViewport is null)
        {
            return;
        }

        _sceneViewport.SetScene(_viewModel.Snapshot, _viewModel.RenderOptions, _viewModel.SelectedBodyId, _viewModel.SelectedLightId);
    }

    private void OnViewportPointerPressed(Object? sender, PointerPressedEventArgs e)
    {
        if (_sceneViewport is null || _viewportHost is null)
        {
            return;
        }

        ActivateViewport();
        Point point = e.GetPosition(_viewportHost);
        _lastPointerPosition = point;

        if (_isFlyLookActive)
        {
            return;
        }

        if (e.GetCurrentPoint(_viewportHost).Properties.IsMiddleButtonPressed)
        {
            _isPanning = true;
            _capturedPointer = e.Pointer;
            e.Pointer.Capture(_viewportHost);
            return;
        }

        if (!e.GetCurrentPoint(_viewportHost).Properties.IsLeftButtonPressed)
        {
            return;
        }

        EnterFlyLook(e.Pointer, point);
    }

    private void OnViewportPointerMoved(Object? sender, PointerEventArgs e)
    {
        if (_sceneViewport is null || _viewportHost is null)
        {
            return;
        }

        Point point = e.GetPosition(_viewportHost);
        if (_isFlyLookActive)
        {
            if (_ignoreNextFlyLookMove)
            {
                _ignoreNextFlyLookMove = false;
                return;
            }

            Point viewportCenter = new Point(_viewportHost.Bounds.Width * 0.5, _viewportHost.Bounds.Height * 0.5);
            Double lookDeltaX = point.X - viewportCenter.X;
            Double lookDeltaY = point.Y - viewportCenter.Y;
            if (Math.Abs(lookDeltaX) < 1.25 && Math.Abs(lookDeltaY) < 1.25)
            {
                return;
            }

            _sceneViewport.Orbit(-lookDeltaX * 0.005, lookDeltaY * 0.005);
            CenterLockedPointer();
            return;
        }

        Double deltaX = point.X - _lastPointerPosition.X;
        Double deltaY = point.Y - _lastPointerPosition.Y;
        _lastPointerPosition = point;

        if (_isPanning)
        {
            _sceneViewport.Pan(deltaX, -deltaY);
            return;
        }

    }

    private void OnViewportPointerReleased(Object? sender, PointerReleasedEventArgs e)
    {
        if (_isFlyLookActive)
        {
            return;
        }

        ReleaseViewportGesture(e.Pointer);
    }

    private void OnViewportPointerCaptureLost(Object? sender, PointerCaptureLostEventArgs e)
    {
        if (_isFlyLookActive)
        {
            return;
        }

        ReleaseViewportGesture(e.Pointer);
    }

    private void OnViewportPointerWheelChanged(Object? sender, PointerWheelEventArgs e)
    {
        if (_sceneViewport is null)
        {
            return;
        }

        ActivateViewport();
        _sceneViewport.Zoom(e.Delta.Y * 0.12);
        e.Handled = true;
    }

    private void ReleaseViewportGesture(IPointer pointer)
    {
        if (_viewportHost is not null)
        {
            pointer.Capture(null);
        }

        _capturedPointer = null;
        _isPanning = false;
        _isDraggingSelection = false;
    }

    private void OnWindowKeyDown(Object? sender, KeyEventArgs e)
    {
        if (HandleViewportKeyDown(e))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.P)
        {
            _viewModel.TogglePlayCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnWindowKeyUp(Object? sender, KeyEventArgs e)
    {
        if (HandleViewportKeyUp(e))
        {
            e.Handled = true;
        }
    }

    private void OnViewportKeyDown(Object? sender, KeyEventArgs e)
    {
        if (HandleViewportKeyDown(e))
        {
            e.Handled = true;
        }
    }

    private void OnViewportKeyUp(Object? sender, KeyEventArgs e)
    {
        if (HandleViewportKeyUp(e))
        {
            e.Handled = true;
        }
    }

    private void ActivateViewport()
    {
        if (_viewportHost is null)
        {
            return;
        }

        _viewportInputActive = true;
        _viewportHost.Focus();
    }

    private void EnterFlyLook(IPointer pointer, Point point)
    {
        if (_viewportHost is null)
        {
            return;
        }

        ActivateViewport();
        _isFlyLookActive = true;
        _pressedViewportKeys.Clear();
        _lastPointerPosition = point;
        _capturedPointer = pointer;
        _viewportHost.Cursor = _hiddenCursor;
        pointer.Capture(_viewportHost);
        CenterLockedPointer();
    }

    private void ExitFlyLook()
    {
        IPointer? pointer = _capturedPointer;
        _capturedPointer = null;
        _isFlyLookActive = false;
        _ignoreNextFlyLookMove = false;
        _pressedViewportKeys.Clear();

        if (_viewportHost is not null)
        {
            _viewportHost.Cursor = Cursor.Default;
        }

        if (pointer is not null)
        {
            pointer.Capture(null);
        }
    }

    private void CenterLockedPointer()
    {
        if (_viewportHost is null || !_isFlyLookActive)
        {
            return;
        }

        Point viewportCenter = new Point(_viewportHost.Bounds.Width * 0.5, _viewportHost.Bounds.Height * 0.5);
        PixelPoint screenCenter = _viewportHost.PointToScreen(viewportCenter);
        if (OperatingSystem.IsWindows())
        {
            _ignoreNextFlyLookMove = true;
            SetCursorPos(screenCenter.X, screenCenter.Y);
        }
    }

    private void OnViewportInputTick(Object? sender, EventArgs e)
    {
        if (_sceneViewport is null || !_isFlyLookActive)
        {
            return;
        }

        Double right = 0.0;
        Double up = 0.0;
        Double forward = 0.0;

        if (_pressedViewportKeys.Contains(Key.W))
        {
            forward += 1.0;
        }

        if (_pressedViewportKeys.Contains(Key.S))
        {
            forward -= 1.0;
        }

        if (_pressedViewportKeys.Contains(Key.D))
        {
            right -= 1.0;
        }

        if (_pressedViewportKeys.Contains(Key.A))
        {
            right += 1.0;
        }

        if (_pressedViewportKeys.Contains(Key.Space))
        {
            up += 1.0;
        }

        if (_pressedViewportKeys.Contains(Key.LeftCtrl) || _pressedViewportKeys.Contains(Key.RightCtrl))
        {
            up -= 1.0;
        }

        if (right == 0.0 && up == 0.0 && forward == 0.0)
        {
            return;
        }

        Double multiplier = (_pressedViewportKeys.Contains(Key.LeftShift) || _pressedViewportKeys.Contains(Key.RightShift)) ? 10.0 : 1.0;
        _sceneViewport.MoveRelative(right * multiplier, up * multiplier, forward * multiplier);
    }

    private Boolean HandleViewportKeyDown(KeyEventArgs e)
    {
        if (!_viewportInputActive)
        {
            return false;
        }

        if (e.Key == Key.Escape)
        {
            if (_isFlyLookActive)
            {
                ExitFlyLook();
                return true;
            }

            return false;
        }

        if (!_isFlyLookActive)
        {
            return false;
        }

        if (e.Key == Key.W
            || e.Key == Key.A
            || e.Key == Key.S
            || e.Key == Key.D
            || e.Key == Key.Space
            || e.Key == Key.LeftCtrl
            || e.Key == Key.RightCtrl
            || e.Key == Key.LeftShift
            || e.Key == Key.RightShift)
        {
            _pressedViewportKeys.Add(e.Key);
            return true;
        }

        return false;
    }

    private Boolean HandleViewportKeyUp(KeyEventArgs e)
    {
        if (!_viewportInputActive || !_isFlyLookActive)
        {
            return false;
        }

        if (_pressedViewportKeys.Contains(e.Key))
        {
            _pressedViewportKeys.Remove(e.Key);
            return true;
        }

        return false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern Boolean SetCursorPos(Int32 x, Int32 y);
}
