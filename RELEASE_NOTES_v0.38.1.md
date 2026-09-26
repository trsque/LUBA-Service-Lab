# LUBA Service Lab v0.38.1

Hotfix for the multi-robot workspace build.

- Fixed CS0104 ambiguity between WPF `System.Windows.Controls.UserControl` and WinForms `System.Windows.Forms.UserControl` in `RobotWorkspaceControl`.
- Explicitly uses the WPF `Button` and `MessageBox` types in the multi-robot shell to avoid the same WPF/WinForms ambiguity after the first compiler error is resolved.
- No functional changes to the v0.38.0 multi-robot architecture.
