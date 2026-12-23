#nullable enable

namespace Myra.Graphics2D.UI.Virtualization
{
	/// <summary>
	/// The rules a table draws between its cells. Every brush is null by default, which draws nothing -
	/// grid lines are a decision, not a default.
	/// </summary>
	/// <remarks>
	/// Lines are painted by the table over its own content rather than as widget borders: a row is a
	/// recycled widget and its neighbours change on every scroll tick, so a border on the row would move
	/// with the pool slot instead of staying between two rows.
	/// </remarks>
	public sealed class TableGridLines
	{
		/// <summary>Line between one row and the next.</summary>
		public IBrush? RowBrush { get; set; }

		/// <summary>Thickness of the row line, in pixels.</summary>
		public int RowWidthPx { get; set; } = 1;

		/// <summary>Line between one column and the next, drawn the full height of the table.</summary>
		public IBrush? ColumnBrush { get; set; }

		/// <summary>Thickness of the column line, in pixels.</summary>
		public int ColumnWidthPx { get; set; } = 1;

		/// <summary>Line under the header row.</summary>
		public IBrush? HeaderBrush { get; set; }

		/// <summary>Thickness of the header line, in pixels.</summary>
		public int HeaderWidthPx { get; set; } = 1;

		/// <summary>Whether anything here would draw at all.</summary>
		public bool IsEmpty => RowBrush == null && ColumnBrush == null && HeaderBrush == null;

		/// <summary>Copies another set, for style application.</summary>
		/// <param name="other">Set to copy, or null to clear every brush.</param>
		public void CopyFrom(TableGridLines? other)
		{
			RowBrush = other?.RowBrush;
			ColumnBrush = other?.ColumnBrush;
			HeaderBrush = other?.HeaderBrush;

			if (other == null)
			{
				return;
			}

			RowWidthPx = other.RowWidthPx;
			ColumnWidthPx = other.ColumnWidthPx;
			HeaderWidthPx = other.HeaderWidthPx;
		}
	}
}
