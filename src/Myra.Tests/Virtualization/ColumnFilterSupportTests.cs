using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>
	/// What a column offers a filtering UI. The assertions that matter are the ones proving an operator's
	/// delegate builds a clause that actually keeps the right rows - a catalogue that merely listed names
	/// would pass everything else here.
	/// </summary>
	[TestFixture]
	public class ColumnFilterSupportTests
	{
		private static Func<Entry, bool> Compile(FilterClause<Entry> clause) =>
			PredicateVisitor<Entry>.Compile(clause);

		private static FilterClause<Entry> Build(TableColumn<Entry> column, string name, params object?[] values) =>
			column.FilterSupport!.Find(name)!.CreateClause(values);

		[Test]
		public void AColumnOffersItsTypesTestsWithoutBeingAsked()
		{
			Assert.IsNotNull(Columns.Name().FilterSupport, "a text column offered nothing");
			Assert.IsNotNull(Columns.Level().FilterSupport, "a number column offered nothing");
			Assert.IsNotNull(Columns.Flagged().FilterSupport, "a bool column offered nothing");

			Assert.AreEqual(FilterOperators.Contains, Columns.Name().FilterSupport!.Default!.Name);
			Assert.AreEqual(FilterOperators.Equal, Columns.Level().FilterSupport!.Default!.Name);
		}

		/// <summary>Filtering needs both a test to run and a name to refer to the column by.</summary>
		[Test]
		public void AColumnIsFilterableOnlyWithTestsAndAKey()
		{
			var keyed = Columns.Name();
			Assert.IsTrue(keyed.IsFilterable);

			keyed.FilterSupport = null;
			Assert.IsFalse(keyed.IsFilterable, "opting out left it filterable");

			var unkeyed = TableColumn.Text<Entry>("Name", e => e.Name);
			Assert.IsNotNull(unkeyed.FilterSupport, "it still offers tests");
			Assert.IsFalse(unkeyed.IsFilterable, "nothing could name this column to a source");
		}

		/// <summary>
		/// A column puts its own catalogue back without the caller knowing its concrete type, which is
		/// what a reference held as <see cref="TableColumn{T}"/> is.
		/// </summary>
		[Test]
		public void AColumnCanPutItsOwnTestsBack()
		{
			TableColumn<Entry> column = Columns.Name();

			column.FilterSupport = column.FilterSupport!.Only(FilterOperators.Equal);
			Assert.AreEqual(1, column.FilterSupport!.Operators.Count);

			column.ResetFilterSupport();
			Assert.Greater(column.FilterSupport!.Operators.Count, 1, "the narrowing was not undone");

			column.FilterSupport = null;
			column.ResetFilterSupport();
			Assert.IsNotNull(column.FilterSupport, "an opt-out was not undone");

			TableColumn<Entry> image = TableColumn.Image<Entry>("Icon", _ => null);
			image.ResetFilterSupport();
			Assert.IsNull(image.FilterSupport, "a column with nothing to offer offered something");
		}

		/// <summary>A column carrying no value offers nothing, with nobody having to say so.</summary>
		[Test]
		public void AColumnWithNoValueOffersNothing()
		{
			var image = TableColumn.Image<Entry>("Icon", _ => null);

			Assert.IsNull(image.FilterSupport);
			Assert.IsFalse(image.IsFilterable);
		}

		[Test]
		public void ATextOperatorBuildsAClauseThatFilters()
		{
			var name = Columns.Name();

			Assert.IsTrue(Compile(Build(name, FilterOperators.Contains, "boa"))(Columns.Row("The Boat")));
			Assert.IsFalse(Compile(Build(name, FilterOperators.Contains, "xyz"))(Columns.Row("The Boat")));
			Assert.IsTrue(Compile(Build(name, FilterOperators.StartsWith, "the"))(Columns.Row("The Boat")));
			Assert.IsTrue(Compile(Build(name, FilterOperators.EndsWith, "oat"))(Columns.Row("The Boat")));
			Assert.IsTrue(Compile(Build(name, FilterOperators.NotEqual, "x"))(Columns.Row("The Boat")));
		}

		/// <summary>Is-one-of takes several values through a single input.</summary>
		[Test]
		public void TextIsOneOfSplitsItsInput()
		{
			var match = Compile(Build(Columns.Name(), FilterOperators.In, "boat, cart"));

			Assert.IsTrue(match(Columns.Row("A cart")));
			Assert.IsTrue(match(Columns.Row("The Boat")));
			Assert.IsFalse(match(Columns.Row("Neither")));
		}

		/// <summary>
		/// Blank, not strictly null: a cell holding "" reads as empty to whoever is looking at it.
		/// </summary>
		[Test]
		public void TextEmptinessCountsBlankAsEmpty()
		{
			var name = Columns.Name();
			var empty = Compile(Build(name, FilterOperators.IsEmpty));
			var notEmpty = Compile(Build(name, FilterOperators.IsNotEmpty));

			Assert.IsTrue(empty(Columns.Row(string.Empty)));
			Assert.IsTrue(empty(Columns.Row(null)));
			Assert.IsFalse(empty(Columns.Row("x")));
			Assert.IsTrue(notEmpty(Columns.Row("x")));
			Assert.IsFalse(notEmpty(Columns.Row(string.Empty)));
		}

		/// <summary>Values arrive as a UI had them, which for a number column is text.</summary>
		[Test]
		public void ANumberOperatorConvertsTheTextItIsGiven()
		{
			var level = Columns.Level();

			Assert.IsTrue(Compile(Build(level, FilterOperators.Greater, "5"))(Columns.Row(level: 7)));
			Assert.IsFalse(Compile(Build(level, FilterOperators.Greater, "5"))(Columns.Row(level: 5)));
			Assert.IsTrue(Compile(Build(level, FilterOperators.GreaterOrEqual, 5))(Columns.Row(level: 5)));
			Assert.IsTrue(Compile(Build(level, FilterOperators.Between, "3", "8"))(Columns.Row(level: 5)));
			Assert.IsFalse(Compile(Build(level, FilterOperators.Between, "3", "8"))(Columns.Row(level: 9)));
		}

		/// <summary>The null tests exist only where null is something the column can hold.</summary>
		[Test]
		public void NullTestsAreOfferedOnlyWhereNullIsPossible()
		{
			Assert.IsNull(Columns.Level().FilterSupport!.Find(FilterOperators.IsNull),
				"an int column offered a test that says nothing about it");
			Assert.IsNotNull(Columns.Score().FilterSupport!.Find(FilterOperators.IsNull));

			var score = Columns.Score();

			Assert.IsTrue(Compile(Build(score, FilterOperators.IsNull))(Columns.Row(score: null)));
			Assert.IsFalse(Compile(Build(score, FilterOperators.IsNull))(Columns.Row(score: 1)));
		}

		/// <summary>A boolean's editor is the choice of operator, so neither takes a value.</summary>
		[Test]
		public void BooleanTestsTakeNoValue()
		{
			var flagged = Columns.Flagged();

			CollectionAssert.IsEmpty(flagged.FilterSupport!.Find(FilterOperators.IsTrue)!.Values);
			Assert.IsTrue(Compile(Build(flagged, FilterOperators.IsTrue))(Columns.Row(flagged: true)));
			Assert.IsTrue(Compile(Build(flagged, FilterOperators.IsFalse))(Columns.Row(flagged: false)));
		}

		/// <summary>The input count is the arity, and a UI reads the kinds off it.</summary>
		[Test]
		public void AnOperatorSaysWhatItsInputsAre()
		{
			var level = Columns.Level();

			var between = level.FilterSupport!.Find(FilterOperators.Between)!;
			CollectionAssert.AreEqual(
				new[] { FilterValueKind.Number, FilterValueKind.Number }, between.Values);

			Assert.AreEqual(1, level.FilterSupport!.Find(FilterOperators.Equal)!.Values.Count);
			CollectionAssert.AreEqual(
				new[] { FilterValueKind.Text },
				Columns.Name().FilterSupport!.Find(FilterOperators.Contains)!.Values);
		}

		/// <summary>Dates are ordered like numbers and edited nothing like them.</summary>
		[Test]
		public void ADateColumnAsksForDateEditors()
		{
			var when = TableColumn.Number<Entry, DateTime>("When", _ => DateTime.MinValue, remoteKey: "when");

			CollectionAssert.AreEqual(
				new[] { FilterValueKind.Date },
				when.FilterSupport!.Find(FilterOperators.Equal)!.Values);
		}

		/// <summary>Wrong value counts are caught before whatever closure would have failed on them.</summary>
		[Test]
		public void AnOperatorRefusesTheWrongNumberOfValues()
		{
			var between = Columns.Level().FilterSupport!.Find(FilterOperators.Between)!;

			Assert.Throws<ArgumentException>(() => between.CreateClause(new object?[] { "3" }));
			Assert.Throws<ArgumentNullException>(() => between.CreateClause(null));
		}

		[Test]
		public void TheOfferedSetCanBeNarrowedAndRelabelled()
		{
			var name = Columns.Name();

			name.FilterSupport = name.FilterSupport!
				.Only(FilterOperators.Equal, FilterOperators.Contains)
				.WithLabel(FilterOperators.Contains, "Has text");

			CollectionAssert.AreEqual(
				new[] { FilterOperators.Equal, FilterOperators.Contains },
				Names(name.FilterSupport!),
				"narrowing did not keep the order it was given");

			Assert.AreEqual("Has text", name.FilterSupport!.Find(FilterOperators.Contains)!.Label);
			Assert.AreEqual("Has text", name.FilterSupport!.Default!.Label,
				"the default still carries the label it had before");
		}

		/// <summary>A default survives narrowing, or is dropped with the operator it named.</summary>
		[Test]
		public void NarrowingKeepsADefaultOnlyWhileItSurvives()
		{
			var catalogue = Columns.Name().FilterSupport!;

			Assert.AreEqual(
				FilterOperators.Contains,
				catalogue.Only(FilterOperators.Contains, FilterOperators.Equal).Default!.Name);

			Assert.IsNull(
				catalogue.Only(FilterOperators.Equal).Default,
				"a default that did not survive was kept anyway");
		}

		[Test]
		public void ShapingDoesNotDisturbTheCatalogueItCameFrom()
		{
			var name = Columns.Name();
			var original = name.FilterSupport!;

			var narrowed = original.Only(FilterOperators.Equal);

			Assert.AreEqual(1, narrowed.Operators.Count);
			Assert.Greater(original.Operators.Count, 1, "the original was narrowed with the copy");
		}

		[Test]
		public void AnOperatorOfTheConsumersOwnJoinsTheRest()
		{
			var name = Columns.Name();
			var vowel = new FilterOperator<Entry>(
				"startsWithVowel",
				_ => name.Matches(value => value.Length > 0 && "aeiouAEIOU".IndexOf(value[0]) >= 0),
				label: "Starts with a vowel");

			name.FilterSupport = name.FilterSupport!.And(vowel);

			Assert.AreSame(vowel, name.FilterSupport!.Find("startsWithVowel"));
			Assert.IsTrue(Compile(Build(name, "startsWithVowel"))(Columns.Row("Anvil")));
			Assert.IsFalse(Compile(Build(name, "startsWithVowel"))(Columns.Row("Boat")));
		}

		/// <summary>A stored filter names an operator, so two of a name would be unresolvable.</summary>
		[Test]
		public void TwoOperatorsCannotShareAName()
		{
			var name = Columns.Name();
			var clash = new FilterOperator<Entry>(FilterOperators.Contains, _ => name.Contains("x"));

			Assert.Throws<ArgumentException>(() => name.FilterSupport!.And(clash));
			Assert.Throws<ArgumentException>(() => new FilterSupport<Entry>(Array.Empty<FilterOperator<Entry>>()));
		}

		[Test]
		public void AColumnConvertsValuesIntoItsOwnType()
		{
			Assert.AreEqual(7, Columns.Level().ConvertValue("7"));
			Assert.AreEqual(7, Columns.Level().ConvertValue(7));
			Assert.IsNull(Columns.Score().ConvertValue(string.Empty), "a nullable column reads blank as null");
			Assert.Throws<ArgumentException>(() => Columns.Level().ConvertValue(string.Empty));
			Assert.Throws<FormatException>(() => Columns.Level().ConvertValue("not a number"));
		}

		private static string[] Names(FilterSupport<Entry> support)
		{
			var names = new string[support.Operators.Count];
			for (var i = 0; i < names.Length; i++)
			{
				names[i] = support.Operators[i].Name;
			}

			return names;
		}
	}
}
