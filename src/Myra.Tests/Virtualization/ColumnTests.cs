using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	[TestFixture]
	public class TableColumnTests
	{
		[Test]
		public void HeaderCannotBeNull()
		{
			Assert.Throws<ArgumentNullException>(() => TableColumn.Text<Entry>(null, e => e.Name));
			Assert.Throws<ArgumentNullException>(() => Columns.Name().Header = null);
		}

		[Test]
		public void AccessorCannotBeNull()
		{
			Assert.Throws<ArgumentNullException>(() => TableColumn.Text<Entry>("Name", null));
			Assert.Throws<ArgumentNullException>(() => TableColumn.Image<Entry>("Icon", null));
		}

		[Test]
		public void SizingDefaultsToAutoAndFallsBackToItWhenCleared()
		{
			var column = Columns.Name();

			Assert.AreEqual(ColumnSizingType.Auto, column.Sizing.Type);

			column.Sizing = ColumnSizing.Pixels(60);
			Assert.AreEqual(ColumnSizingType.Pixels, column.Sizing.Type);

			column.Sizing = null;
			Assert.AreEqual(ColumnSizingType.Auto, column.Sizing.Type);
		}

		[Test]
		public void FactoriesCarryHeaderAndRemoteKey()
		{
			var column = TableColumn.Number<Entry, int>("Level", e => e.Level, ColumnSizing.Pixels(60), "level");

			Assert.AreEqual("Level", column.Header);
			Assert.AreEqual("level", column.RemoteKey);
			Assert.AreEqual(60f, column.Sizing.Value);
		}

		[Test]
		public void AnImageColumnIsInMemoryOnly()
		{
			var column = TableColumn.Image<Entry>("Icon", _ => null);

			Assert.IsNull(column.RemoteKey, "an image has no remote column to sort or filter on");
		}

		[Test]
		public void SortTermsCarryTheColumnAndDirection()
		{
			var level = Columns.Level();

			var ascending = level.Ascending();
			var descending = level.Descending();

			Assert.AreSame(level, ascending.Column);
			Assert.IsFalse(ascending.Descending);
			Assert.IsTrue(descending.Descending);
		}

		[Test]
		public void SortTermsRejectANullColumn()
		{
			Assert.Throws<ArgumentNullException>(() => new SortSpec<Entry>(null, false));
		}
	}

	[TestFixture]
	public class ColumnComparerTests
	{
		private static List<Entry> Sorted(IComparer<Entry> comparer, params Entry[] rows)
		{
			var list = new List<Entry>(rows);
			list.Sort(comparer);

			return list;
		}

		[Test]
		public void AscendingOrdersLowToHigh()
		{
			var sorted = Sorted(Columns.Level().CreateComparer(false),
				Columns.Row(level: 3), Columns.Row(level: 1), Columns.Row(level: 2));

			CollectionAssert.AreEqual(new[] { 1, 2, 3 }, sorted.ConvertAll(e => e.Level));
		}

		[Test]
		public void DescendingOrdersHighToLow()
		{
			var sorted = Sorted(Columns.Level().CreateComparer(true),
				Columns.Row(level: 3), Columns.Row(level: 1), Columns.Row(level: 2));

			CollectionAssert.AreEqual(new[] { 3, 2, 1 }, sorted.ConvertAll(e => e.Level));
		}

		[Test]
		public void NullableValuesSortWithNullFirstAscending()
		{
			var sorted = Sorted(Columns.Score().CreateComparer(false),
				Columns.Row(score: 2), Columns.Row(score: null), Columns.Row(score: 1));

			CollectionAssert.AreEqual(new int?[] { null, 1, 2 }, sorted.ConvertAll(e => e.Score));
		}

		[Test]
		public void TextSortsByTheDefaultStringOrdering()
		{
			var sorted = Sorted(Columns.Name().CreateComparer(false),
				Columns.Row("charlie"), Columns.Row("alpha"), Columns.Row("bravo"));

			CollectionAssert.AreEqual(new[] { "alpha", "bravo", "charlie" }, sorted.ConvertAll(e => e.Name));
		}

		[Test]
		public void AnImageColumnHasNoComparer()
		{
			var column = TableColumn.Image<Entry>("Icon", _ => null);

			Assert.IsNull(column.CreateComparer(false));
			Assert.IsNull(column.CreateComparer(true));
		}

		[Test]
		public void ComparingAnUnorderedTypeThrows()
		{
			var comparer = Columns.TagColumn().CreateComparer(false);

			Assert.Throws<ArgumentException>(() => comparer.Compare(Columns.Row(tag: 1), Columns.Row(tag: 2)));
		}
	}

	[TestFixture]
	public class SizingTests
	{
		[Test]
		public void RowSizingDefaultsToAutoOverOnePage()
		{
			var sizing = new RowSizing();

			Assert.AreEqual(RowSizingType.Auto, sizing.Type);
			Assert.AreEqual(0, sizing.Value, "0 means one page");
		}

		[Test]
		public void RowSizingFactoriesCarryTheirParameter()
		{
			Assert.AreEqual(RowSizingType.Auto, RowSizing.Auto(12).Type);
			Assert.AreEqual(12, RowSizing.Auto(12).Value);
			Assert.AreEqual(RowSizingType.Pixels, RowSizing.Pixels(24).Type);
			Assert.AreEqual(24, RowSizing.Pixels(24).Value);
			Assert.AreEqual(RowSizingType.PerItem, RowSizing.PerItem().Type);
		}

		[Test]
		public void RowSizingRejectsImpossibleParameters()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => RowSizing.Auto(-1));
			Assert.Throws<ArgumentOutOfRangeException>(() => RowSizing.Pixels(0));
			Assert.Throws<ArgumentOutOfRangeException>(() => RowSizing.Pixels(-4));
		}

		[Test]
		public void ColumnSizingDefaultsToAutoOverOnePage()
		{
			var sizing = new ColumnSizing();

			Assert.AreEqual(ColumnSizingType.Auto, sizing.Type);
			Assert.AreEqual(0f, sizing.Value);
		}

		[Test]
		public void ColumnSizingFactoriesCarryTheirParameter()
		{
			Assert.AreEqual(ColumnSizingType.Auto, ColumnSizing.Auto(5).Type);
			Assert.AreEqual(5f, ColumnSizing.Auto(5).Value);
			Assert.AreEqual(ColumnSizingType.Pixels, ColumnSizing.Pixels(80).Type);
			Assert.AreEqual(80f, ColumnSizing.Pixels(80).Value);
			Assert.AreEqual(ColumnSizingType.Part, ColumnSizing.Part(2.5f).Type);
			Assert.AreEqual(2.5f, ColumnSizing.Part(2.5f).Value);
		}

		[Test]
		public void FillCarriesNoWeight()
		{
			// GridLayout's Fill proportion defaults Value to 1 and is counted into the Part total it is
			// never paid from, which quietly shrinks every Part column. Ours must not.
			Assert.AreEqual(ColumnSizingType.Fill, ColumnSizing.Fill().Type);
			Assert.AreEqual(0f, ColumnSizing.Fill().Value);
		}

		[Test]
		public void ColumnSizingRejectsImpossibleParameters()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => ColumnSizing.Auto(-1));
			Assert.Throws<ArgumentOutOfRangeException>(() => ColumnSizing.Pixels(-1));
			Assert.Throws<ArgumentOutOfRangeException>(() => ColumnSizing.Part(0f));
			Assert.Throws<ArgumentOutOfRangeException>(() => ColumnSizing.Part(-1f));
			Assert.Throws<ArgumentOutOfRangeException>(() => ColumnSizing.Part(float.NaN));
		}
	}
}
