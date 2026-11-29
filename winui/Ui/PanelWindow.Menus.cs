using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DesktopOrganizer;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace MyDesktopMenu.Ui
{
    public partial class PanelWindow
    {
        private DesktopItem _hoverItem;
        private DesktopItem _pressItem;
        private DesktopItem _dragItem;
        private DesktopItem _dragOverItem;
        private bool _dropAfter;
        private bool _dropToEnd;
        private Point _pressPoint;
        private int _viewSize = 1; // 0 small 1 medium 2 large
        private object _newCtx;
        private string _sortKey = "manual";
        private bool _sortAsc = true;

        internal void SetMenuOpen(bool open) { _menuOpen = open; }

        // Any open flyout/submenu (or rename dialog) must keep the panel from collapsing.
        internal bool MenuBlocking()
        {
            if (_menuOpen) return true;
            try { return _root.XamlRoot != null && Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(_root.XamlRoot).Count > 0; }
            catch { return false; }
        }

        private static string DesktopDir
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.Desktop); }
        }

        private MenuFlyout NewFlyout()
        {
            var f = new MenuFlyout { ShouldConstrainToRootBounds = false };
            f.Opened += delegate { SetMenuOpen(true); };
            f.Closed += delegate { SetMenuOpen(false); };
            return f;
        }

        private static MenuFlyoutItem Item(string text, string glyph, RoutedEventHandler click, string shortcut = null)
        {
            var mi = new MenuFlyoutItem { Text = text };
            if (glyph != null) mi.Icon = new FontIcon { Glyph = glyph, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
            if (shortcut != null) mi.KeyboardAcceleratorTextOverride = shortcut;
            mi.Click += click;
            return mi;
        }

        internal void ShowBackgroundMenu(Point at)
        {
            if (_keySink != null) _keySink.Focus(FocusState.Programmatic);
            var f = NewFlyout();

            var view = new MenuFlyoutSubItem { Text = "查看" };
            view.Icon = new FontIcon { Glyph = "", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
            string[] sizes = { "小图标", "中图标", "大图标" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var mi = Item(sizes[i], null, delegate { _viewSize = idx; RebuildGrid(); });
                if (idx == _viewSize) mi.Icon = new FontIcon { Glyph = "", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
                view.Items.Add(mi);
            }
            f.Items.Add(view);

            var sort = new MenuFlyoutSubItem { Text = "排序方式" };
            sort.Icon = new FontIcon { Glyph = "", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
            var keys = new[] { new[] { "manual", "手动排序" }, new[] { "name", "名称" }, new[] { "size", "大小" }, new[] { "type", "类型" }, new[] { "date", "修改日期" } };
            foreach (var k in keys)
            {
                string key = k[0];
                var mi = Item(k[1], null, delegate { _sortKey = key; RebuildGrid(); });
                if (key == _sortKey) mi.Icon = new FontIcon { Glyph = "", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
                sort.Items.Add(mi);
            }
            sort.Items.Add(new MenuFlyoutSeparator());
            var asc = Item("递增", null, delegate { _sortAsc = true; RebuildGrid(); });
            var desc = Item("递减", null, delegate { _sortAsc = false; RebuildGrid(); });
            if (_sortAsc) asc.Icon = new FontIcon { Glyph = "", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
            else desc.Icon = new FontIcon { Glyph = "", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
            sort.Items.Add(asc); sort.Items.Add(desc);
            f.Items.Add(sort);

            f.Items.Add(Item("刷新", "", delegate { ShellIcons.ClearCache(); RefreshItems(); }, "F5"));
            f.Items.Add(Item("粘贴", "", async delegate { await PasteAsync(); }, "Ctrl+V"));
            f.Items.Add(new MenuFlyoutSeparator());

            var neu = new MenuFlyoutSubItem { Text = "新建" };
            neu.Icon = new FontIcon { Glyph = "", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe MDL2 Assets") };
            object newCtx = null; uint newFirst = 1;
            if (_newCtx != null) { System.Runtime.InteropServices.Marshal.ReleaseComObject(_newCtx); _newCtx = null; }
            var shellNew = ShellMenu.QueryNewMenu(_hwnd, out newCtx, out newFirst);
            _newCtx = newCtx;
            var added = new System.Collections.Generic.HashSet<string>();
            if (shellNew.Count > 0)
            {
                // Shell "New" verbs E_FAIL outside Explorer's own view, so create via
                // the same ShellNew payloads while keeping the shell's list/icons.
                var typeMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in FileOps.NewMenuTypes()) typeMap[t.Value] = t.Key;
                foreach (var kv in shellNew)
                {
                    if (!added.Add(kv.Text)) continue;
                    uint id = kv.Id;
                    string text = kv.Text;
                    var mi = Item(text, null, delegate
                    {
                        if (text == "文件夹") FileOps.CreateNew(DesktopDir, ".folder", text);
                        else if (text == "快捷方式") FileOps.CreateShortcut(DesktopDir);
                        else if (typeMap.ContainsKey(text)) FileOps.CreateNew(DesktopDir, typeMap[text], text);
                        else ShellMenu.InvokeNew(newCtx, id, newFirst, _hwnd);
                        RefreshItems();
                    });
                    if (kv.Icon != null) mi.Icon = new ImageIcon { Source = FromPng(kv.Icon), Width = 16, Height = 16 };
                    neu.Items.Add(mi);
                }
            }
            else
            {
                var mf = Item("文件夹", null, delegate { FileOps.CreateNew(DesktopDir, ".folder", "文件夹"); RefreshItems(); });
                byte[] i0 = ShellIcons.TypeIconPng(".folder");
                if (i0 != null) mf.Icon = new ImageIcon { Source = FromPng(i0), Width = 16, Height = 16 };
                neu.Items.Add(mf);
                var ms = Item("快捷方式", null, delegate { FileOps.CreateShortcut(DesktopDir); RefreshItems(); });
                byte[] i1 = ShellIcons.TypeIconPng(".lnk");
                if (i1 != null) ms.Icon = new ImageIcon { Source = FromPng(i1), Width = 16, Height = 16 };
                neu.Items.Add(ms);
                foreach (var t in FileOps.NewMenuTypes())
                {
                    if (!added.Add(t.Value)) continue;
                    string ext = t.Key;
                    var mi = Item(t.Value, null, delegate { FileOps.CreateNew(DesktopDir, ext, t.Value); RefreshItems(); });
                    byte[] ic = ShellIcons.TypeIconPng(ext);
                    if (ic != null) mi.Icon = new ImageIcon { Source = FromPng(ic), Width = 16, Height = 16 };
                    neu.Items.Add(mi);
                }
            }
            f.Items.Add(neu);

            f.ShowAt(_root, new FlyoutShowOptions { Position = at });
        }

        private async System.Threading.Tasks.Task SetClipboardAsync(DesktopItem item, bool cut)
        {
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(item.Path);
                var dp = new DataPackage();
                dp.SetStorageItems(new[] { file });
                dp.RequestedOperation = cut ? DataPackageOperation.Move : DataPackageOperation.Copy;
                Clipboard.SetContent(dp);
            }
            catch { }
        }

        private async System.Threading.Tasks.Task PasteAsync()
        {
            try
            {
                var content = Clipboard.GetContent();
                if (!content.Contains(StandardDataFormats.StorageItems)) return;
                var items = await content.GetStorageItemsAsync();
                var paths = new List<string>();
                foreach (var it in items) paths.Add(it.Path);
                if (paths.Count == 0) return;
                bool move = content.RequestedOperation == DataPackageOperation.Move;
                if (move) FileOps.Move(paths, DesktopDir);
                else FileOps.Copy(paths, DesktopDir);
                RefreshItems();
            }
            catch { }
        }

        private void RenameDialog(DesktopItem item)
        {
            var box = new TextBox { Text = item.Name, AcceptsReturn = false, MinWidth = 260 };
            var dlg = new ContentDialog
            {
                Title = "重命名",
                Content = box,
                PrimaryButtonText = "确定",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = _root.XamlRoot
            };
            SetMenuOpen(true);
            dlg.Closed += delegate { SetMenuOpen(false); };
            dlg.PrimaryButtonClick += delegate
            {
                string nn = box.Text.Trim();
                if (nn.Length > 0 && nn != item.Name)
                {
                    // Keep the tile in its manual position after rename.
                    int idx = _settings.ManualOrder.FindIndex(n => string.Equals(n, item.Name, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) { _settings.ManualOrder[idx] = nn; _settings.Save(); }
                    FileOps.Rename(item.Path, nn);
                }
                RefreshItems();
            };
            var _ = dlg.ShowAsync();
        }

        internal void InstallKeys()
        {
            _root.KeyDown += delegate(object s, KeyRoutedEventArgs e)
            {
                if (MenuBlocking()) return;
                bool searchFocused = _search.FocusState != FocusState.Unfocused;
                var k = e.Key;
                if (!searchFocused)
                {
                    if (k == Windows.System.VirtualKey.F5) { ShellIcons.ClearCache(); RefreshItems(); e.Handled = true; return; }
                    if (k == Windows.System.VirtualKey.Delete && _hoverItem != null) { FileOps.Recycle(new[] { _hoverItem.Path }); RefreshItems(); e.Handled = true; return; }
                    if (k == Windows.System.VirtualKey.F2 && _hoverItem != null) { RenameDialog(_hoverItem); e.Handled = true; return; }
                    if (k == Windows.System.VirtualKey.Enter && _hoverItem != null) { OpenItem(_hoverItem); e.Handled = true; return; }
                    if (IsTextKey(k))
                    {
                        _search.Focus(FocusState.Programmatic);
                        _search.Text += CharFor(k);
                        _search.SelectionStart = _search.Text.Length;
                        e.Handled = true;
                        return;
                    }
                }
            };
            _root.PreviewKeyDown += delegate(object s, KeyRoutedEventArgs e)
            {
                if (MenuBlocking()) return;
                bool ctrl = (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control) & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
                if (!ctrl) return;
                if (e.Key == Windows.System.VirtualKey.V) { var _ = PasteAsync(); e.Handled = true; }
                else if (e.Key == Windows.System.VirtualKey.C && _hoverItem != null) { var _ = SetClipboardAsync(_hoverItem, false); e.Handled = true; }
                else if (e.Key == Windows.System.VirtualKey.X && _hoverItem != null) { var _ = SetClipboardAsync(_hoverItem, true); e.Handled = true; }
            };
        }

        private static bool IsTextKey(Windows.System.VirtualKey k)
        {
            return (k >= Windows.System.VirtualKey.A && k <= Windows.System.VirtualKey.Z)
                || (k >= Windows.System.VirtualKey.Number0 && k <= Windows.System.VirtualKey.Number9)
                || k == Windows.System.VirtualKey.Space;
        }

        private static char CharFor(Windows.System.VirtualKey k)
        {
            if (k >= Windows.System.VirtualKey.A && k <= Windows.System.VirtualKey.Z) return (char)('a' + (k - Windows.System.VirtualKey.A));
            if (k >= Windows.System.VirtualKey.Number0 && k <= Windows.System.VirtualKey.Number9) return (char)('0' + (k - Windows.System.VirtualKey.Number0));
            return ' ';
        }

        internal IEnumerable<DesktopItem> SortedItems()
        {
            Func<DesktopItem, long> size = x => { try { return x.IsFolder ? 0 : new FileInfo(x.Path).Length; } catch { return 0; } };
            Func<DesktopItem, DateTime> date = x => { try { return File.GetLastWriteTime(x.Path); } catch { return DateTime.MinValue; } };
            Func<DesktopItem, string> type = x => x.IsFolder ? "文件夹" : Path.GetExtension(x.Path);
            IEnumerable<DesktopItem> q = _all;
            switch (_sortKey)
            {
                case "manual":
                    var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < _settings.ManualOrder.Count; i++) order[_settings.ManualOrder[i]] = i;
                    q = _all.OrderBy(x => order.ContainsKey(x.Name) ? order[x.Name] : int.MaxValue).ThenBy(x => x.Name);
                    break;
                case "size": q = _sortAsc ? q.OrderBy(size) : q.OrderByDescending(size); break;
                case "date": q = _sortAsc ? q.OrderBy(date) : q.OrderByDescending(date); break;
                case "type": q = _sortAsc ? q.OrderBy(type) : q.OrderByDescending(type); break;
                default: q = _sortAsc ? q.OrderBy(x => x.Name) : q.OrderByDescending(x => x.Name); break;
            }
            return q;
        }

        internal void ApplyViewSize()
        {
            if (_grid == null) return;
            if (_viewSize == 0) { _grid.ItemWidth = 76; _grid.ItemHeight = 70; }
            else if (_viewSize == 2) { _grid.ItemWidth = 116; _grid.ItemHeight = 100; }
            else { _grid.ItemWidth = 96; _grid.ItemHeight = 84; }
        }

        internal void BeginPress(DesktopItem item, Point p)
        {
            _pressItem = item; _pressPoint = p; _dragItem = null; _dragOverItem = null;
        }

        // Drive the drag from root-level bubbling events: tile-level moves stop
        // arriving once pointer capture is lost, which froze the ghost mid-drag.
        private void InstallDrag()
        {
            // ScrollViewer marks PointerMoved handled for panning, so plain
            // bubbling never reaches the root while the pointer is over tiles.
            _root.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(delegate(object s, PointerRoutedEventArgs e)
            {
                if (_pressItem == null) return;
                UpdateDrag(e.GetCurrentPoint(_grid).Position);
                if (_dragItem != null)
                {
                    if (_ghost == null) DragVisualStart(_dragItem);
                    DragVisualMove(e.GetCurrentPoint(_root).Position);
                }
            }), true);
            _root.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(delegate(object s, PointerRoutedEventArgs e)
            {
                if (_dragItem == null) return;
                if (e.GetCurrentPoint(_root).Properties.PointerUpdateKind != Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased) return;
                UpdateDrag(e.GetCurrentPoint(_grid).Position);
                EndDrag();
                e.Handled = true;
            }), true);
        }

        // Unexpected capture loss must not commit a half-finished drag.
        internal void CancelDrag()
        {
            if (_dragItem == null && _pressItem == null) return;
            _pressItem = null; _dragItem = null; _dragOverItem = null;
            DragVisualEnd();
            if (_refreshPending) { _refreshPending = false; RefreshItems(); }
        }

        internal void UpdateDrag(Point p)
        {
            if (_pressItem == null) return;
            if (_dragItem == null)
            {
                if (Math.Abs(p.X - _pressPoint.X) < 10 && Math.Abs(p.Y - _pressPoint.Y) < 10) return;
                _dragItem = _pressItem;
            }
            _dragOverItem = ItemAt(p);
            // Left half of a cell means "before it", right half means "after it",
            // matching where the user visually aims instead of drag direction.
            _dropAfter = _grid.ItemWidth > 0 && (p.X % _grid.ItemWidth) >= _grid.ItemWidth / 2;
            // Dropping in the empty area below the last row appends to the end.
            _dropToEnd = false;
            if (_dragOverItem == null && _grid.Children.Count > 0 && _grid.ItemWidth > 0)
            {
                int cols = Math.Max(1, (int)(_grid.ActualWidth / _grid.ItemWidth));
                int rows = (_grid.Children.Count + cols - 1) / cols;
                if (p.X >= 0 && p.X <= _grid.ActualWidth && p.Y >= rows * _grid.ItemHeight)
                    _dropToEnd = true;
            }
        }

        internal bool EndDrag()
        {
            if (_dragItem == null) { _pressItem = null; return false; }
            var drag = _dragItem; var over = _dragOverItem;
            bool toEnd = _dropToEnd;
            _pressItem = null; _dragItem = null; _dragOverItem = null; _dropToEnd = false;
            DragVisualEnd();
            var names = new List<string>(_settings.ManualOrder);
            foreach (var x in _all) if (!names.Contains(x.Name)) names.Add(x.Name);
            if (toEnd)
            {
                names.Remove(drag.Name);
                names.Add(drag.Name);
                _settings.ManualOrder = names;
                _settings.Save();
                _sortKey = "manual";
                RebuildGrid();
                if (_refreshPending) { _refreshPending = false; RefreshItems(); }
                return true;
            }
            // Dropping outside any tile cancels the move; appending to the end
            // here used to teleport tiles when the pointer landed in a gap.
            if (over == null || over.Name == drag.Name)
            {
                if (_refreshPending) { _refreshPending = false; RefreshItems(); }
                return true;
            }
            int di = names.IndexOf(drag.Name);
            int oi = names.IndexOf(over.Name);
            names.Remove(drag.Name);
            int desired = oi + (_dropAfter ? 1 : 0);
            int idx = desired - (di < desired ? 1 : 0);
            names.Insert(idx, drag.Name);
            _settings.ManualOrder = names;
            _settings.Save();
            _sortKey = "manual";
            RebuildGrid();
            if (_refreshPending)
            {
                _refreshPending = false;
                RefreshItems();
            }
            return true;
        }

        private DesktopItem ItemAt(Point p)
        {
            try
            {
                // FindElementsInHostCoordinates expects root-relative points, not
                // grid-relative ones; skipping the transform hit the wrong row.
                Point host = _grid.TransformToVisual(_root).TransformPoint(p);
                var hits = Microsoft.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(host, _grid);
                foreach (var h in hits)
                {
                    var b = h as Border;
                    if (b != null && b.Tag is DesktopItem) return (DesktopItem)b.Tag;
                }
                // Pointer landed in the gap between tiles (large view): snap to the
                // nearest cell instead of reporting empty space.
                if (p.X >= 0 && p.Y >= 0)
                {
                    int cols = Math.Max(1, (int)(_grid.ActualWidth / _grid.ItemWidth));
                    int col = (int)(p.X / _grid.ItemWidth);
                    int row = (int)(p.Y / _grid.ItemHeight);
                    int idx = row * cols + col;
                    if (col < cols && idx < _grid.Children.Count)
                    {
                        var b = _grid.Children[idx] as Border;
                        if (b != null && b.Tag is DesktopItem) return (DesktopItem)b.Tag;
                    }
                }
            }
            catch { }
            return null;
        }

        private Canvas _dragLayer;
        private Image _ghost;
        private Border _dragTile;
        private bool _refreshPending;

        private void EnsureDragLayer()
        {
            if (_dragLayer != null || _layout == null) return;
            _dragLayer = new Canvas { IsHitTestVisible = false };
            Grid.SetRowSpan(_dragLayer, 3);
            _layout.Children.Add(_dragLayer);
        }

        internal void DragVisualStart(DesktopItem item)
        {
            EnsureDragLayer();
            Border tile = null;
            foreach (UIElement c in _grid.Children)
            {
                var b = c as Border;
                if (b != null && ReferenceEquals(b.Tag, item)) { tile = b; break; }
            }
            if (tile == null) return;
            _dragTile = tile;
            tile.Opacity = 0.3;
            var icon = ((Image)((StackPanel)tile.Child).Children[0]).Source;
            _ghost = new Image
            {
                Source = icon,
                Width = 48,
                Height = 48,
                Opacity = 0.8,
                IsHitTestVisible = false
            };
            _dragLayer.Children.Add(_ghost);
        }

        internal void DragVisualMove(Point pInRoot)
        {
            if (_ghost == null) return;
            Canvas.SetLeft(_ghost, pInRoot.X - 24);
            Canvas.SetTop(_ghost, pInRoot.Y - 24);
        }

        internal void DragVisualEnd()
        {
            if (_ghost != null && _dragLayer != null) _dragLayer.Children.Remove(_ghost);
            _ghost = null;
            if (_dragTile != null) _dragTile.Opacity = 1.0;
            _dragTile = null;
        }
    }
}