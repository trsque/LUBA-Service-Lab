# LUBA Service Lab v0.38.2

Build hotfix for the multi-robot workspace introduced in v0.38.0.

- Fixed WPF/WinForms namespace ambiguity in `MainWindow.xaml.cs` by explicitly using WPF `Brush`/`Brushes` aliases.
- Fixed two lift fail-stop compile errors by converting the last measured `double` lift height to the integer millimetre command expected by `SetLiftHeightAsync` using rounding.
- Explicitly discard the shutdown `Dispatcher.BeginInvoke` operation to avoid the unawaited-call compiler warning in the shell window.
- No protocol packet formats or robot-control semantics were changed by this hotfix.
