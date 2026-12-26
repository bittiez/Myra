#nullable enable

using System;
using Microsoft.Xna.Framework;
using Myra.Events;

namespace Myra.Graphics2D.UI.Virtualization
{
	// Wheel, thumb drag and track paging. Scroll input is handled before selection input, so dragging a
	// scrollbar never also picks a row.
	partial class VirtualTable<T>
	{
		#region Private members

		private int _horizontalOffset;
		private Orientation _dragOrientation;
		private int? _dragStart;
		private int _dragStartOffset;

		private StickEdges _stickEdges = StickEdges.None;
		private Orientation _pageOrientation;

		/// <summary>Row a <see cref="ScrollIntoView"/> is still owed, or -1.</summary>
		private int _bringIntoView = -1;
		private int _pageDirection;
		private DateTime _nextPageRepeat;

		#endregion

		#region Public accessors

		/// <summary>
		/// Which extent edges the view follows when rows arrive while it is parked there.
		/// </summary>
		public StickEdges StickEdges
		{
			get => _stickEdges;

			set
			{
				if (value == _stickEdges)
				{
					return;
				}

				_stickEdges = value;

				// Engagement is decided during layout, so assigning this has to schedule one - otherwise
				// setting it while already parked at an edge would never take hold.
				InvalidateArrange();
			}
		}

		/// <summary>How close to an edge still counts as being at it.</summary>
		public int StickThresholdPx { get; set; } = 4;

		/// <summary>
		/// Whether the view is currently following an edge. Assigning engages or disengages it now; the
		/// automatic rules still apply from the next scroll onwards, so this is not a forced stick.
		/// </summary>
		/// <remarks>
		/// Forced stick - snapping on every append regardless of where the user is - is deliberately not
		/// built. Handle <see cref="RowsAppended"/> and call <see cref="ScrollToEnd"/> for that.
		/// </remarks>
		public bool IsSticking { get; set; }

		/// <summary>Delay before a held track click starts repeating.</summary>
		public TimeSpan PageRepeatDelay { get; set; } = TimeSpan.FromMilliseconds(400);

		/// <summary>Interval between repeats while a track click is held.</summary>
		public TimeSpan PageRepeatInterval { get; set; } = TimeSpan.FromMilliseconds(60);

		/// <summary>
		/// Rows the view moves per wheel notch.
		/// </summary>
		/// <remarks>
		/// Rows, not pixels: a pixel step small enough to feel smooth is unusably slow over tall rows, and
		/// one large enough for tall rows overshoots short ones.
		/// </remarks>
		public int ScrollMultiplier { get; set; } = 3;

		/// <summary>Pixels the view is scrolled to the right.</summary>
		public int HorizontalOffset => _horizontalOffset;

		/// <summary>The vertical track's rectangle. Visible to the test assembly only.</summary>
		internal Rectangle VerticalScrollFrameForTest => _scrollBars.VerticalFrame;

		/// <summary>Height the rows are laid out in. Visible to the test assembly only.</summary>
		internal int ViewportHeightForTest => _viewportBounds.Height;

		#endregion

		#region Public methods

		/// <summary>Scrolls so a row is in view, as far as the extent allows.</summary>
		/// <param name="index">Row to bring into view.</param>
		public void ScrollToIndex(int index)
		{
			var map = _virtualizer.ExtentMap;
			if (map == null || map.Count == 0)
			{
				return;
			}

			if (index < 0)
			{
				index = 0;
			}

			if (index > map.Count - 1)
			{
				index = map.Count - 1;
			}

			SetScrollOffset(map.OffsetOf(index));
		}

		/// <summary>
		/// Scrolls the least distance that brings a row fully into view, and nothing at all when it is
		/// already there.
		/// </summary>
		/// <param name="index">Row to bring into view.</param>
		/// <remarks>
		/// Distinct from <see cref="ScrollToIndex"/>, which always parks the row at the top. That is what a
		/// jump wants and the wrong thing for a cursor: walking down with the arrow keys would re-align the
		/// view on every press instead of moving one row at a time.
		/// </remarks>
		public void ScrollIntoView(int index)
		{
			BringIntoView(index);

			// Asked for again at the next layout, against the viewport as it is then. The height read
			// above belongs to the last pass, and anything that resizes the viewport between the two -
			// the header appearing, a scrollbar taking its gutter, the window itself - leaves the row
			// that much short of the edge.
			_bringIntoView = index;
			InvalidateArrange();
		}

		/// <summary>
		/// Scrolls the least distance that brings a row into view, against the viewport as it stands.
		/// </summary>
		/// <param name="index">Row to bring into view.</param>
		private void BringIntoView(int index)
		{
			var map = _virtualizer.ExtentMap;
			if (map == null || map.Count == 0 || _viewportBounds.Height <= 0)
			{
				return;
			}

			index = Math.Clamp(index, 0, map.Count - 1);

			var top = map.OffsetOf(index);
			var bottom = map.OffsetOf(index + 1);

			if (top < _scrollOffset)
			{
				SetScrollOffset(top);

				return;
			}

			if (bottom > _scrollOffset + _viewportBounds.Height)
			{
				SetScrollOffset(bottom - _viewportBounds.Height);
			}
		}

		/// <summary>Re-applies a pending <see cref="ScrollIntoView"/> now the viewport is settled.</summary>
		private void ApplyPendingScrollIntoView()
		{
			if (_bringIntoView < 0)
			{
				return;
			}

			var index = _bringIntoView;
			_bringIntoView = -1;

			BringIntoView(index);
		}

		/// <summary>
		/// How many rows a page step covers: what the viewport currently shows, at least one.
		/// </summary>
		/// <returns>The row count.</returns>
		internal int PageRowCount()
		{
			var map = _virtualizer.ExtentMap;
			if (map == null || map.Count == 0 || _viewportBounds.Height <= 0)
			{
				return 1;
			}

			// Read off the map rather than divided out of a row height, so a table of uneven rows pages by
			// what is actually on screen.
			var first = map.IndexAt(_scrollOffset);
			var last = map.IndexAt(Math.Max(_scrollOffset, _scrollOffset + _viewportBounds.Height - 1));

			return Math.Max(1, last - first);
		}

		/// <summary>Scrolls to the row a key names, if the source can place it.</summary>
		/// <param name="key">Key to look up.</param>
		/// <returns>False when the source cannot place the key, which is a normal answer for a row that
		/// has never been loaded.</returns>
		public bool TryScrollToKey(object key)
		{
			if (key == null || _source == null || !_source.TryGetIndexOf(key, out var index))
			{
				return false;
			}

			ScrollToIndex(index);

			return true;
		}

		/// <summary>Scrolls to the top.</summary>
		public void ScrollToStart() => SetScrollOffset(0);

		/// <summary>Scrolls as far down as the extent allows.</summary>
		public void ScrollToEnd() => SetScrollOffset(int.MaxValue);

		/// <summary>Moves the view sideways, clamped on the next layout pass.</summary>
		/// <param name="offset">Pixels to scroll right by.</param>
		public void SetHorizontalOffset(int offset)
		{
			if (offset < 0)
			{
				offset = 0;
			}

			if (offset == _horizontalOffset)
			{
				return;
			}

			_horizontalOffset = offset;
			InvalidateArrange();
			ScrollPositionChanged?.Invoke(this, EventArgs.Empty);
		}

		#endregion

		#region Myra overrides

		/// <summary>
		/// Only claims the wheel when there is somewhere to go, so a table that fits lets the wheel
		/// through to whatever is behind it.
		/// </summary>
		protected internal override bool AcceptsMouseWheel => _scrollBars.Vertical.IsScrollable;

		/// <inheritdoc />
		public override void OnMouseWheel(float delta)
		{
			base.OnMouseWheel(delta);

			if (!_scrollBars.Vertical.IsScrollable)
			{
				return;
			}

			var map = _virtualizer.ExtentMap;
			var step = Math.Max(1, ScrollMultiplier) * (map?.MinRowHeight ?? 1);

			SetScrollOffset(delta < 0 ? _scrollOffset + step : _scrollOffset - step);
		}

		/// <inheritdoc />
		public override void OnTouchDown(TouchEventArgs args)
		{
			base.OnTouchDown(args);

			if (Desktop == null)
			{
				return;
			}

			var touchPosition = Desktop.TouchPosition;
			if (touchPosition == null)
			{
				return;
			}

			var localPoint = ToLocal(touchPosition.Value);

			if (args.Button == TouchButton.Left && HandleScrollBarTouch(localPoint, touchPosition.Value))
			{
				return;
			}

			if (args.Button == TouchButton.Left && HandleResizeTouch(localPoint, touchPosition.Value))
			{
				return;
			}

			// Before the header and the row: a click inside the selection column means the check, not a
			// sort and not an ordinary row click.
			if (args.Button == TouchButton.Left && HandleSelectionColumnTouch(localPoint))
			{
				return;
			}

			if (args.Button == TouchButton.Left && HandleHeaderTouch(localPoint))
			{
				ArmColumnReorder(localPoint, touchPosition.Value);

				return;
			}

			if (args.Button == TouchButton.Right)
			{
				HandleContextMenu(localPoint, touchPosition.Value);

				return;
			}

			HandleSelectionTouch(args, localPoint);
		}

		#endregion

		#region Private methods

		/// <summary>
		/// Starts a thumb drag, or pages the view when the track itself is clicked.
		/// </summary>
		/// <param name="localPoint">Touch position in the table's coordinates.</param>
		/// <param name="globalPoint">Touch position in desktop coordinates, which the drag measures against.</param>
		/// <returns>True when the scrollbars consumed the touch.</returns>
		private bool HandleScrollBarTouch(Point localPoint, Point globalPoint)
		{
			if (_scrollBars.HitTestThumb(localPoint, out var orientation))
			{
				_dragOrientation = orientation;
				_dragStart = orientation == Orientation.Vertical ? globalPoint.Y : globalPoint.X;
				_dragStartOffset = orientation == Orientation.Vertical ? _scrollOffset : _horizontalOffset;

				return true;
			}

			if (_scrollBars.IsVerticalVisible && _scrollBars.VerticalFrame.Contains(localPoint))
			{
				BeginPaging(Orientation.Vertical, localPoint.Y < _scrollBars.VerticalThumb.Top ? -1 : 1);

				return true;
			}

			if (_scrollBars.IsHorizontalVisible && _scrollBars.HorizontalFrame.Contains(localPoint))
			{
				BeginPaging(Orientation.Horizontal, localPoint.X < _scrollBars.HorizontalThumb.Left ? -1 : 1);

				return true;
			}

			return false;
		}

		/// <summary>
		/// Follows a thumb drag. Measured from where the drag began rather than accumulated per move, so
		/// rounding in the thumb-to-offset mapping cannot drift over a long drag.
		/// </summary>
		private void DesktopTouchMoved(object sender, MyraEventArgs args)
		{
			// One handler pair serves both drag machines. Two subscriptions would mean two chances to miss
			// an unsubscribe, and a missed one leaks the whole table through Desktop's event.
			UpdateColumnResize();
			UpdateColumnReorder();

			if (_dragStart == null || Desktop?.TouchPosition == null)
			{
				return;
			}

			var position = Desktop.TouchPosition.Value;
			var thumbDelta = (_dragOrientation == Orientation.Vertical ? position.Y : position.X) - _dragStart.Value;
			var scrollDelta = _scrollBars.ThumbDeltaToScrollDelta(thumbDelta, _dragOrientation);

			if (_dragOrientation == Orientation.Vertical)
			{
				SetScrollOffset(_dragStartOffset + scrollDelta);
			}
			else
			{
				SetHorizontalOffset(_dragStartOffset + scrollDelta);
			}
		}

		/// <summary>
		/// Re-evaluates whether the view is parked at an edge it should follow. Runs whenever the offset
		/// settles, which is what makes engagement automatic in both directions - scroll away and it
		/// lets go, come back and it takes hold again.
		/// </summary>
		private void UpdateSticking()
		{
			IsSticking = StickEdges != StickEdges.None && IsAtFollowedEdge(out _);
		}

		/// <summary>Whether the view sits within the threshold of an edge <see cref="StickEdges"/> covers.</summary>
		/// <param name="atEnd">True when the edge in question is the bottom.</param>
		/// <returns>True when parked at a followed edge.</returns>
		private bool IsAtFollowedEdge(out bool atEnd)
		{
			atEnd = false;

			var map = _virtualizer.ExtentMap;
			if (map == null || StickEdges == StickEdges.None)
			{
				return false;
			}

			var maximum = Math.Max(0, map.Extent - _scrollBars.Vertical.Viewport);
			var nearStart = _scrollOffset <= StickThresholdPx;
			var nearEnd = maximum - _scrollOffset <= StickThresholdPx;

			switch (StickEdges)
			{
				case StickEdges.Start:
					return nearStart;

				case StickEdges.End:
					atEnd = true;

					return nearEnd;

				case StickEdges.Both:
					// Both at once only happens when the content fits, where it makes no difference.
					atEnd = nearEnd && !nearStart;

					return nearStart || nearEnd;

				default:
					return false;
			}
		}

		private void DesktopTouchUp(object sender, MyraEventArgs args)
		{
			_dragStart = null;
			_pageDirection = 0;
			EndColumnResize();
			EndColumnReorder();
		}

		/// <summary>Pages once and arms the repeat, the way a browser's scrollbar track behaves.</summary>
		/// <param name="orientation">Axis to page.</param>
		/// <param name="direction">-1 to page towards the start, 1 towards the end.</param>
		private void BeginPaging(Orientation orientation, int direction)
		{
			_pageOrientation = orientation;
			_pageDirection = direction;
			_nextPageRepeat = DateTime.UtcNow + PageRepeatDelay;

			PageOnce();
		}

		private void PageOnce()
		{
			if (_pageOrientation == Orientation.Vertical)
			{
				var page = Math.Max(1, _scrollBars.Vertical.Viewport);
				SetScrollOffset(_scrollOffset + page * _pageDirection);

				return;
			}

			var horizontalPage = Math.Max(1, _scrollBars.Horizontal.Viewport);
			SetHorizontalOffset(_horizontalOffset + horizontalPage * _pageDirection);
		}

		/// <summary>
		/// Continues a held track click. Driven from render because a held button produces no further
		/// input events, and render is the only per-frame hook that ignores layout staleness.
		/// </summary>
		private void UpdatePaging()
		{
			if (_pageDirection == 0)
			{
				return;
			}

			// A release outside the table never reaches TouchUp, so re-read the button rather than trust it.
			if (Desktop?.TouchPosition == null)
			{
				_pageDirection = 0;

				return;
			}

			var now = DateTime.UtcNow;
			if (now < _nextPageRepeat)
			{
				return;
			}

			_nextPageRepeat = now + PageRepeatInterval;
			PageOnce();
		}

		#endregion
	}
}
