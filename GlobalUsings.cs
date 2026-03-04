// ─── Resolve WPF vs WinForms namespace conflicts ───────────────────────────
// Adding UseWindowsForms to csproj causes ambiguity for common type names.
// These global aliases pin every file to the correct WPF types by default.

global using Application    = System.Windows.Application;
global using UserControl    = System.Windows.Controls.UserControl;
global using Brush          = System.Windows.Media.Brush;
global using Brushes        = System.Windows.Media.Brushes;
global using SolidColorBrush = System.Windows.Media.SolidColorBrush;
global using Color          = System.Windows.Media.Color;
global using Image          = System.Windows.Controls.Image;
global using MessageBox     = System.Windows.MessageBox;
global using Clipboard      = System.Windows.Clipboard;
global using Cursors        = System.Windows.Input.Cursors;
// WinForms types still accessible via full name:
// System.Windows.Forms.Application, System.Windows.Forms.NotifyIcon, etc.
