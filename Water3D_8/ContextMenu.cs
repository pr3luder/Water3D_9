using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Water3D
{
    /// <summary>A mouse context menu whose actions receive the screen position where it was opened.</summary>
    public sealed class ContextMenu : DrawableGameComponent
    {
        private sealed class MenuItem
        {
            public string Label;
            public Action<Point> Action;
            public Func<bool> Enabled;
        }

        private readonly List<MenuItem> items = new List<MenuItem>();
        private readonly SpriteFont font;
        private SpriteBatch spriteBatch;
        private Texture2D pixel;
        private Rectangle bounds;
        private Point origin;
        private bool open;
        private bool previousLeft;
        private bool previousRight;
        private bool previousEscape;
        private bool consumeLeft;
        private bool wasActive;
        private int rowHeight;
        private int firstVisibleItem;
        private int visibleItems;
        private int anchorRow;
        private int previousWheel;

        public ContextMenu(Game game, SpriteFont font) : base(game)
        {
            this.font = font ?? throw new ArgumentNullException(nameof(font));
        }

        public bool IsOpen { get { return open; } }

        public void AddAction(string label, Action<Point> action, Func<bool> enabled = null)
        {
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("An action label is required.", nameof(label));
            if (action == null)
                throw new ArgumentNullException(nameof(action));
            foreach (char character in label)
                if (!font.Characters.Contains(character))
                    throw new ArgumentException("The menu font does not contain all characters in the label.", nameof(label));
            if (items.Exists(item => item.Label == label))
                throw new ArgumentException("A menu action with this label already exists.", nameof(label));
            items.Add(new MenuItem { Label = label, Action = action, Enabled = enabled });
            if (open)
                UpdateLayout();
        }

        public bool RemoveAction(string label)
        {
            if (string.IsNullOrWhiteSpace(label))
                throw new ArgumentException("An action label is required.", nameof(label));
            int index = items.FindIndex(item => item.Label == label);
            if (index < 0)
                return false;
            items.RemoveAt(index);
            if (items.Count == 0)
                open = false;
            else if (open)
                UpdateLayout();
            return true;
        }

        protected override void LoadContent()
        {
            spriteBatch = new SpriteBatch(GraphicsDevice);
            pixel = new Texture2D(GraphicsDevice, 1, 1);
            pixel.SetData(new[] { Color.White });
            base.LoadContent();
        }

        protected override void UnloadContent()
        {
            pixel?.Dispose();
            spriteBatch?.Dispose();
            base.UnloadContent();
        }

        private void Open(Point position)
        {
            if (items.Count == 0)
                return;
            origin = position;
            firstVisibleItem = 0;
            UpdateLayout();
            open = true;
        }

        private void UpdateLayout()
        {
            Viewport viewport = GraphicsDevice.Viewport;
            rowHeight = Math.Max(font.LineSpacing + 12, 28);
            int width = 120;
            foreach (MenuItem item in items)
                width = Math.Max(width, (int)Math.Ceiling(font.MeasureString(item.Label).X) + 24);
            visibleItems = Math.Min(items.Count, Math.Max(1, (viewport.Height - 4) / rowHeight));
            firstVisibleItem = MathHelper.Clamp(firstVisibleItem, 0, items.Count - visibleItems);
            int height = Math.Min(rowHeight * visibleItems + 4, viewport.Height);
            width = Math.Min(width, viewport.Width);
            int availableBelow = Math.Max(0, (viewport.Y + viewport.Height - origin.Y - 2 - (rowHeight - rowHeight / 2)) / rowHeight);
            anchorRow = Math.Max(0, visibleItems - 1 - availableBelow);
            int x = MathHelper.Clamp(origin.X - width / 2, viewport.X, viewport.X + viewport.Width - width);
            int y = MathHelper.Clamp(origin.Y - 2 - rowHeight / 2 - anchorRow * rowHeight, viewport.Y, viewport.Y + viewport.Height - height);
            bounds = new Rectangle(x, y, width, height);
        }

        private int ItemIndexForRow(int row)
        {
            // Wrap the other actions above the anchor when there is not enough room below it.
            return firstVisibleItem + (row - anchorRow + visibleItems) % visibleItems;
        }

        /// <summary>Handles mouse and escape input; returns true when gameplay mouse input must be suppressed.</summary>
        public bool HandleInput(MouseState mouse, KeyboardState keyboard, bool active)
        {
            bool left = mouse.LeftButton == ButtonState.Pressed;
            bool right = mouse.RightButton == ButtonState.Pressed;
            bool escape = keyboard.IsKeyDown(Keys.Escape);
            if (!active || !wasActive)
            {
                open = false;
                consumeLeft = left;
                previousLeft = left;
                previousRight = right;
                previousEscape = escape;
                previousWheel = mouse.ScrollWheelValue;
                wasActive = active;
                return !active || consumeLeft;
            }

            bool handled = open || consumeLeft;
            Point position = new Point(mouse.X, mouse.Y);
            if (open)
            {
                UpdateLayout();
                if (mouse.ScrollWheelValue != previousWheel)
                {
                    int direction = mouse.ScrollWheelValue < previousWheel ? 1 : -1;
                    firstVisibleItem = MathHelper.Clamp(firstVisibleItem + direction, 0, items.Count - visibleItems);
                }
            }
            if (right && !previousRight)
            {
                Open(position);
                handled = true;
            }
            else if (open && escape && !previousEscape)
            {
                open = false;
                handled = true;
            }
            else if (open && left && !previousLeft)
            {
                consumeLeft = true;
                handled = true;
                int row = Math.Min(visibleItems - 1, Math.Max(0, position.Y - bounds.Y - 2) / rowHeight);
                int index = ItemIndexForRow(row);
                if (bounds.Contains(position) && index < items.Count)
                {
                    MenuItem item = items[index];
                    if (item.Enabled == null || item.Enabled())
                    {
                        open = false;
                        item.Action(origin);
                    }
                }
                else
                    open = false;
            }
            if (!left)
                consumeLeft = false;
            previousLeft = left;
            previousRight = right;
            previousEscape = escape;
            previousWheel = mouse.ScrollWheelValue;
            return handled;
        }

        public override void Draw(GameTime gameTime)
        {
            if (!open)
                return;
            MouseState mouse = Mouse.GetState();
            Point pointer = new Point(mouse.X, mouse.Y);
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            spriteBatch.Draw(pixel, bounds, Color.Black * 0.85f);
            for (int rowIndex = 0; rowIndex < visibleItems; rowIndex++)
            {
                int i = ItemIndexForRow(rowIndex);
                int y = bounds.Y + 2 + rowIndex * rowHeight;
                if (y + rowHeight > bounds.Bottom)
                    break;
                Rectangle row = new Rectangle(bounds.X + 2, y, Math.Max(0, bounds.Width - 4), rowHeight);
                bool enabled = items[i].Enabled == null || items[i].Enabled();
                if (enabled && row.Contains(pointer))
                    spriteBatch.Draw(pixel, row, Color.CornflowerBlue * 0.7f);
                spriteBatch.DrawString(font, items[i].Label, new Vector2(row.X + 10, y + (rowHeight - font.LineSpacing) / 2), enabled ? Color.White : Color.Gray);
            }
            spriteBatch.End();
        }
    }
}
