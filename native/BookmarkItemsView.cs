using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Twui
{
    internal sealed class BookmarkItemsView : ScrollableControl
    {
        private readonly Func<BookmarkItem, Image> _imageFor;
        private readonly Action<BookmarkItem> _activateItem;
        private readonly Action<BookmarkItem> _deleteItem;
        private readonly Action<BookmarkItem, Point> _showContextMenu;
        private readonly SolidBrush _cardBrush;
        private readonly SolidBrush _fieldBrush;
        private readonly SolidBrush _deleteBrush;
        private readonly Font _authorFont;
        private IList<BookmarkItem> _items =
            new List<BookmarkItem>();
        private readonly Dictionary<BookmarkItem, ItemText>
            _itemText =
                new Dictionary<BookmarkItem, ItemText>();
        private bool _gallery;
        private bool _updatingScrollExtent;

        public event EventHandler ViewportChanged;

        public BookmarkItemsView(
            Func<BookmarkItem, Image> imageFor,
            Action<BookmarkItem> activateItem,
            Action<BookmarkItem> deleteItem,
            Action<BookmarkItem, Point> showContextMenu,
            Color background, Color card, Color field,
            Font itemFont)
        {
            _imageFor = imageFor;
            _activateItem = activateItem;
            _deleteItem = deleteItem;
            _showContextMenu = showContextMenu;
            BackColor = background;
            _cardBrush = new SolidBrush(card);
            _fieldBrush = new SolidBrush(field);
            _deleteBrush = new SolidBrush(
                Color.FromArgb(160, 0, 0, 0));
            Font = itemFont;
            _authorFont = new Font(itemFont, FontStyle.Bold);
            AutoScroll = true;
            Cursor = Cursors.Hand;
            TabStop = false;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Opaque,
                true);
        }

        public void SetItems(
            IList<BookmarkItem> items, bool gallery)
        {
            _items = items ?? new List<BookmarkItem>();
            _gallery = gallery;
            _itemText.Clear();
            UpdateScrollExtent();
            AutoScrollPosition = Point.Empty;
            Invalidate();
        }

        public BookmarkItem FirstVisibleItem(
            Func<BookmarkItem, bool> predicate)
        {
            if (_items.Count == 0) return null;

            int scrollY = -AutoScrollPosition.Y;
            if (_gallery)
            {
                int columns = GalleryColumns();
                int firstRow = scrollY / 208;
                int lastRow =
                    (scrollY + ClientSize.Height) / 208;
                int first = firstRow * columns;
                int end = Math.Min(_items.Count,
                    (lastRow + 1) * columns);
                for (int i = first; i < end; i++)
                {
                    if (predicate(_items[i]))
                        return _items[i];
                }
            }
            else
            {
                int first = Math.Max(0, scrollY / 92);
                int end = Math.Min(_items.Count,
                    (scrollY + ClientSize.Height) / 92 + 1);
                for (int i = first; i < end; i++)
                {
                    if (predicate(_items[i]))
                        return _items[i];
                }
            }
            return null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (_items.Count == 0)
            {
                TextRenderer.DrawText(
                    e.Graphics,
                    Loc.T("まだ何も保存されていません"),
                    Font,
                    new Point(12, 16),
                    Color.FromArgb(165, 165, 175));
                return;
            }

            int scrollY = -AutoScrollPosition.Y;
            if (_gallery)
            {
                int columns = GalleryColumns();
                int firstRow = scrollY / 208;
                int lastRow =
                    (scrollY + ClientSize.Height) / 208;
                int first = firstRow * columns;
                int end = Math.Min(_items.Count,
                    (lastRow + 1) * columns);
                for (int i = first; i < end; i++)
                {
                    DrawGalleryItem(e.Graphics, i,
                        ClientItemBounds(i));
                }
            }
            else
            {
                int first = Math.Max(0, scrollY / 92);
                int end = Math.Min(_items.Count,
                    (scrollY + ClientSize.Height) / 92 + 1);
                for (int i = first; i < end; i++)
                {
                    DrawDetailItem(e.Graphics, i,
                        ClientItemBounds(i));
                }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScrollExtent();
            Invalidate();
            RaiseViewportChanged();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            UpdateScrollExtent();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
            RaiseViewportChanged();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Rectangle bounds;
            BookmarkItem item = ItemAt(e.Location, out bounds);
            if (item == null) return;

            if (e.Button == MouseButtons.Right)
            {
                _showContextMenu(item, e.Location);
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (DeleteBounds(bounds).Contains(
                    ToContentPoint(e.Location)))
                {
                    _deleteItem(item);
                }
                else
                {
                    _activateItem(item);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _cardBrush.Dispose();
                _fieldBrush.Dispose();
                _deleteBrush.Dispose();
                _authorFont.Dispose();
                // Drop the text cache and item
                // references; Font itself belongs
                // to the parent form and is not
                // disposed here.
                _itemText.Clear();
                _items = new List<BookmarkItem>();
                ViewportChanged = null;
            }
            base.Dispose(disposing);
        }

        private void DrawDetailItem(
            Graphics graphics, int index, Rectangle bounds)
        {
            BookmarkItem item = _items[index];
            ItemText text = GetItemText(item);
            graphics.FillRectangle(_cardBrush, bounds);

            Rectangle thumbnail = new Rectangle(
                bounds.X + 8, bounds.Y + 8, 72, 72);
            graphics.FillRectangle(_fieldBrush, thumbnail);
            DrawThumbnail(graphics, item, thumbnail);

            TextRenderer.DrawText(
                graphics, text.Author, _authorFont,
                new Point(bounds.X + 92, bounds.Y + 7),
                Color.White, TextFormatFlags.NoPadding);
            if (text.Date.Length > 0)
            {
                TextRenderer.DrawText(
                    graphics, text.Date, Font,
                    new Point(bounds.X + 102 + text.AuthorWidth,
                        bounds.Y + 8),
                    Color.FromArgb(165, 165, 175),
                    TextFormatFlags.NoPadding);
            }
            TextRenderer.DrawText(
                graphics, item.Text ?? "", Font,
                new Rectangle(bounds.X + 92, bounds.Y + 30,
                    Math.Max(0, bounds.Width - 140), 36),
                Color.FromArgb(231, 233, 234),
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.WordBreak);
            TextRenderer.DrawText(
                graphics, text.Tags, Font,
                new Rectangle(bounds.X + 92, bounds.Y + 68,
                    Math.Max(0, bounds.Width - 140), 16),
                Color.FromArgb(165, 165, 175),
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding);
            DrawDeleteButton(graphics,
                DeleteBounds(bounds), Color.FromArgb(165, 165, 175));
        }

        private void DrawGalleryItem(
            Graphics graphics, int index, Rectangle bounds)
        {
            BookmarkItem item = _items[index];
            ItemText text = GetItemText(item);
            graphics.FillRectangle(_cardBrush, bounds);

            Rectangle thumbnail = new Rectangle(
                bounds.X + 4, bounds.Y + 4, 160, 160);
            graphics.FillRectangle(_fieldBrush, thumbnail);
            DrawThumbnail(graphics, item, thumbnail);
            TextRenderer.DrawText(
                graphics, text.GalleryAuthor, Font,
                new Rectangle(bounds.X + 8, bounds.Y + 168,
                    152, 18),
                Color.White,
                TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding);
            DrawDeleteButton(graphics,
                DeleteBounds(bounds), Color.White);
        }

        private void DrawThumbnail(
            Graphics graphics, BookmarkItem item,
            Rectangle bounds)
        {
            Image image = _imageFor(item);
            if (image == null ||
                image.Width <= 0 ||
                image.Height <= 0)
            {
                return;
            }

            float scale = Math.Min(
                (float)bounds.Width / image.Width,
                (float)bounds.Height / image.Height);
            int width = Math.Max(1, (int)(image.Width * scale));
            int height = Math.Max(1, (int)(image.Height * scale));
            var destination = new Rectangle(
                bounds.X + (bounds.Width - width) / 2,
                bounds.Y + (bounds.Height - height) / 2,
                width, height);
            graphics.DrawImage(image, destination);
        }

        private void DrawDeleteButton(
            Graphics graphics, Rectangle bounds, Color color)
        {
            if (_gallery)
            {
                graphics.FillRectangle(_deleteBrush, bounds);
            }
            TextRenderer.DrawText(
                graphics, "✕", Font, bounds, color,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding);
        }

        private BookmarkItem ItemAt(
            Point clientPoint, out Rectangle itemBounds)
        {
            itemBounds = Rectangle.Empty;
            Point contentPoint = ToContentPoint(clientPoint);
            if (_gallery)
            {
                int columns = GalleryColumns();
                int column = contentPoint.X / 176;
                int row = contentPoint.Y / 208;
                if (column < 0 || column >= columns ||
                    row < 0)
                {
                    return null;
                }
                int index = row * columns + column;
                if (index >= _items.Count)
                {
                    return null;
                }
                itemBounds = ItemBounds(index);
                if (!itemBounds.Contains(contentPoint))
                    return null;
                return _items[index];
            }

            int detailIndex = contentPoint.Y / 92;
            if (detailIndex < 0 ||
                detailIndex >= _items.Count)
            {
                return null;
            }
            itemBounds = ItemBounds(detailIndex);
            if (!itemBounds.Contains(contentPoint))
                return null;
            return _items[detailIndex];
        }

        private Point ToContentPoint(Point point)
        {
            point.Offset(
                -AutoScrollPosition.X,
                -AutoScrollPosition.Y);
            return point;
        }

        private Rectangle ItemBounds(int index)
        {
            if (_gallery)
            {
                int columns = GalleryColumns();
                int x = index % columns * 176 + 4;
                int y = index / columns * 208 + 4;
                return new Rectangle(x, y, 168, 200);
            }
            int rowWidth = Math.Max(320,
                ClientSize.Width - 24);
            return new Rectangle(
                4, index * 92 + 2, rowWidth, 88);
        }

        private Rectangle ClientItemBounds(int index)
        {
            Rectangle bounds = ItemBounds(index);
            bounds.Offset(
                AutoScrollPosition.X,
                AutoScrollPosition.Y);
            return bounds;
        }

        private Rectangle DeleteBounds(Rectangle itemBounds)
        {
            return _gallery
                ? new Rectangle(itemBounds.X + 138,
                    itemBounds.Y + 4, 26, 26)
                : new Rectangle(itemBounds.Right - 38,
                    itemBounds.Y + 6, 30, 30);
        }

        private int GalleryColumns()
        {
            return Math.Max(1, ClientSize.Width / 176);
        }

        private ItemText GetItemText(BookmarkItem item)
        {
            ItemText text;
            if (_itemText.TryGetValue(item, out text))
            {
                return text;
            }
            string date = "";
            DateTime added;
            if (DateTime.TryParse(item.Added, out added))
            {
                date = added.ToString("yyyy/MM/dd HH:mm");
            }
            string author = "@" + (item.Author ?? "");
            int mediaCount = item.Media == null
                ? 0 : item.Media.Count;
            text = new ItemText
            {
                Author = author,
                AuthorWidth = TextRenderer.MeasureText(
                    author, _authorFont,
                    Size.Empty, TextFormatFlags.NoPadding).Width,
                GalleryAuthor = author +
                    (mediaCount > 1
                        ? "  " + mediaCount
                        : ""),
                Date = date,
                Tags = string.Join(
                    "  ",
                    item.Folders == null
                        ? new string[0]
                        : item.Folders.ToArray()) +
                    (mediaCount > 0
                        ? "   " + Loc.T("メディアあり")
                        : ""),
            };
            _itemText.Add(item, text);
            return text;
        }

        private void UpdateScrollExtent()
        {
            if (_updatingScrollExtent)
            {
                return;
            }
            _updatingScrollExtent = true;
            try
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    int width;
                    int height;
                    if (_gallery)
                    {
                        int columns = GalleryColumns();
                        int rows = (_items.Count + columns - 1) /
                            columns;
                        width = 0;
                        height = rows * 208 + 12;
                    }
                    else
                    {
                        width = Math.Max(ClientSize.Width,
                            Math.Max(320,
                                ClientSize.Width - 24) + 8);
                        height = _items.Count * 92 + 12;
                    }
                    var extent = new Size(width, height);
                    if (AutoScrollMinSize == extent)
                    {
                        break;
                    }
                    AutoScrollMinSize = extent;
                }
            }
            finally
            {
                _updatingScrollExtent = false;
            }
        }

        private void RaiseViewportChanged()
        {
            var handler = ViewportChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private sealed class ItemText
        {
            public string Author;
            public int AuthorWidth;
            public string GalleryAuthor;
            public string Date;
            public string Tags;
        }
    }
}
