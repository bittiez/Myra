using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// The values a column can be filtered by: a vocabulary the column names, or the population the source
	/// holds.
	/// </summary>
	[TestFixture]
	public class TableTermsTests
	{
		private static List<Entry> Rows() =>
			new List<Entry>
			{
				Columns.Row("boat", 1),
				Columns.Row("cart", 2),
				Columns.Row("boat", 3),
				Columns.Row("sled", 4)
			};

		private static VirtualTable<Entry> MakeTable(ITableSource<Entry> source = null)
		{
			var table = new VirtualTable<Entry> { Source = source ?? new InMemoryRowSource<Entry>(Rows()) };

			table.Columns.Add(TableColumn.Text<Entry>("Name", e => e.Name, remoteKey: "name"));
			table.Columns.Add(TableColumn.Number<Entry, int>("Level", e => e.Level, remoteKey: "level"));

			return table;
		}

		private static IReadOnlyList<object> Terms(VirtualTable<Entry> table, int column) =>
			table.GetTermsAsync(table.Columns[column]).GetAwaiter().GetResult();

		/// <summary>Each value once, in the order it is first met.</summary>
		[Test]
		public void ASourceSaysWhichValuesAColumnHolds()
		{
			var table = MakeTable();

			CollectionAssert.AreEqual(new object[] { "boat", "cart", "sled" }, Terms(table, 0));
			CollectionAssert.AreEqual(new object[] { 1, 2, 3, 4 }, Terms(table, 1));
		}

		/// <summary>A column naming its own vocabulary is not asked to load anything.</summary>
		[Test]
		public void AColumnsOwnVocabularyWins()
		{
			var table = MakeTable();
			var asked = 0;

			table.Columns[0].FilterSupport = table.Columns[0].FilterSupport!.WithTerms(_ =>
			{
				asked++;

				return new ValueTask<IReadOnlyList<object>>(new object[] { "one", "two" });
			});

			CollectionAssert.AreEqual(new object[] { "one", "two" }, Terms(table, 0));
			Assert.AreEqual(1, asked);
			CollectionAssert.AreEqual(new object[] { 1, 2, 3, 4 }, Terms(table, 1), "the other column is unaffected");
		}

		/// <summary>
		/// A source that cannot enumerate its population answers with nothing, which a UI shows as a box to
		/// type in rather than a list to pick from.
		/// </summary>
		[Test]
		public void ASourceThatCannotEnumerateSaysNothing()
		{
			var table = MakeTable(new FakeTableSource<Entry>());

			CollectionAssert.IsEmpty(Terms(table, 0));
		}

		[Test]
		public void TermsNeedAColumn()
		{
			var table = MakeTable();

			Assert.ThrowsAsync<ArgumentNullException>(async () => await table.GetTermsAsync(null));
			Assert.ThrowsAsync<ArgumentNullException>(
				async () => await new InMemoryRowSource<Entry>(Rows()).GetTermsAsync(null, CancellationToken.None));
		}

		/// <summary>A walk over everything the source holds is cancellable.</summary>
		[Test]
		public void AWalkCanBeCancelled()
		{
			var source = new InMemoryRowSource<Entry>(Rows());

			using var cancelled = new CancellationTokenSource();
			cancelled.Cancel();

			Assert.ThrowsAsync<OperationCanceledException>(
				async () => await source.GetTermsAsync(Columns.Name(), cancelled.Token));
		}

		/// <summary>A column carrying no value of its own has nothing to offer.</summary>
		[Test]
		public void AColumnWithNoValueHasNoTerms()
		{
			var table = MakeTable();
			var image = TableColumn.Image<Entry>("Icon", _ => null);

			table.Columns.Add(image);

			CollectionAssert.AreEqual(new object[] { null }, Terms(table, 2));
		}
	}
}
