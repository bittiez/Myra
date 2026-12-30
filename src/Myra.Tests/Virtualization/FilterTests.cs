using System;
using System.Collections.Generic;
using Myra.Graphics2D.UI.Virtualization;
using NUnit.Framework;

namespace Myra.Tests.Virtualization
{
	/// <summary>Row shape the filter and column tests read.</summary>
	internal sealed class Entry
	{
		public string Name { get; set; }

		/// <summary>A second text field, so a search over more than one column has somewhere to look.</summary>
		public string Note { get; set; }

		public int Level { get; set; }
		public bool Flagged { get; set; }
		public int? Score { get; set; }
		public Tag Tag { get; set; }
	}

	/// <summary>Value type with equality but no ordering, to pin which comparer each operator uses.</summary>
	internal struct Tag
	{
		public int Id { get; set; }
	}

	internal static class Columns
	{
		public static TextColumn<Entry> Name() => TableColumn.Text<Entry>("Name", e => e.Name, remoteKey: "name");

		public static NumberColumn<Entry, int> Level() =>
			TableColumn.Number<Entry, int>("Level", e => e.Level, remoteKey: "level");

		public static NumberColumn<Entry, int?> Score() =>
			TableColumn.Number<Entry, int?>("Score", e => e.Score, remoteKey: "score");

		public static BoolColumn<Entry> Flagged() =>
			TableColumn.Bool<Entry>("Flagged", e => e.Flagged, remoteKey: "flagged");

		public static NumberColumn<Entry, Tag> TagColumn() =>
			TableColumn.Number<Entry, Tag>("Tag", e => e.Tag);

		public static Entry Row(string name = "x", int level = 0, bool flagged = false, int? score = null,
			int tag = 0, string note = "") =>
			new Entry
			{
				Name = name, Note = note, Level = level, Flagged = flagged, Score = score,
				Tag = new Tag { Id = tag }
			};
	}

	[TestFixture]
	public class FilterClauseCompositionTests
	{
		[Test]
		public void AndOfThreeIsOneNodeOfThreeChildren()
		{
			var level = Columns.Level();
			var a = level.Equal(1);
			var b = level.Equal(2);
			var c = level.Equal(3);

			var combined = a & b & c;

			var and = (AndClause<Entry>)combined;
			Assert.AreEqual(3, and.Children.Count);
			CollectionAssert.AreEqual(new[] { a, b, c }, and.Children);
		}

		[Test]
		public void AndSplicesBothSidesWhenEachIsAlreadyAnAnd()
		{
			var level = Columns.Level();
			var left = level.Equal(1) & level.Equal(2);
			var right = level.Equal(3) & level.Equal(4);

			var and = (AndClause<Entry>)(left & right);

			Assert.AreEqual(4, and.Children.Count);
		}

		[Test]
		public void OrOfThreeIsOneNodeOfThreeChildren()
		{
			var level = Columns.Level();

			var or = (OrClause<Entry>)(level.Equal(1) | level.Equal(2) | level.Equal(3));

			Assert.AreEqual(3, or.Children.Count);
		}

		[Test]
		public void MixedOperatorsDoNotFlattenAcrossEachOther()
		{
			var level = Columns.Level();
			var inner = level.Equal(1) & level.Equal(2);

			var or = (OrClause<Entry>)(inner | level.Equal(3));

			Assert.AreEqual(2, or.Children.Count);
			Assert.AreSame(inner, or.Children[0]);
			Assert.IsInstanceOf<AndClause<Entry>>(or.Children[0]);
		}

		[Test]
		public void NegationWrapsWithoutCollapsing()
		{
			var level = Columns.Level();
			var inner = level.Equal(1);

			var not = (NotClause<Entry>)!inner;

			Assert.AreSame(inner, not.Inner);
			Assert.IsInstanceOf<NotClause<Entry>>(!not);
		}

		[Test]
		public void OperatorsRejectNullOperands()
		{
			var clause = Columns.Level().Equal(1);

			Assert.Throws<ArgumentNullException>(() => _ = clause & null);
			Assert.Throws<ArgumentNullException>(() => _ = null & clause);
			Assert.Throws<ArgumentNullException>(() => _ = clause | null);
			Assert.Throws<ArgumentNullException>(() => _ = null | clause);
			Assert.Throws<ArgumentNullException>(() => _ = !(FilterClause<Entry>)null);
		}

		[Test]
		public void BetweenIsSugarForTwoBounds()
		{
			var and = (AndClause<Entry>)Columns.Level().Between(3, 7);

			Assert.AreEqual(2, and.Children.Count);
			Assert.AreEqual(CompareOp.GreaterOrEqual, ((CompareClause<Entry, int>)and.Children[0]).Op);
			Assert.AreEqual(CompareOp.LessOrEqual, ((CompareClause<Entry, int>)and.Children[1]).Op);
		}

		[Test]
		public void NaryNodesCopyTheirChildrenSoLaterMutationCannotReachThem()
		{
			var level = Columns.Level();
			var source = new List<FilterClause<Entry>> { level.Equal(1), level.Equal(2) };

			var and = new AndClause<Entry>(source);
			source.Add(level.Equal(3));

			Assert.AreEqual(2, and.Children.Count);
		}

		[Test]
		public void InCopiesItsValues()
		{
			var level = Columns.Level();
			var values = new List<int> { 1, 2 };

			var clause = (InClause<Entry, int>)new InClause<Entry, int>(level, values);
			values.Add(3);

			Assert.AreEqual(2, clause.Values.Count);
		}

		[Test]
		public void ClauseConstructorsRejectNulls()
		{
			var level = Columns.Level();
			var name = Columns.Name();

			Assert.Throws<ArgumentNullException>(() => new AndClause<Entry>(null));
			Assert.Throws<ArgumentNullException>(() => new OrClause<Entry>(null));
			Assert.Throws<ArgumentNullException>(() => new NotClause<Entry>(null));
			Assert.Throws<ArgumentNullException>(() => new CompareClause<Entry, int>(null, CompareOp.Equal, 1));
			Assert.Throws<ArgumentNullException>(() => new TextClause<Entry>(null, TextOp.Contains, "a", StringComparison.Ordinal));
			Assert.Throws<ArgumentNullException>(() => new TextClause<Entry>(name, TextOp.Contains, null, StringComparison.Ordinal));
			Assert.Throws<ArgumentNullException>(() => new InClause<Entry, int>(level, null));
			Assert.Throws<ArgumentNullException>(() => new InClause<Entry, int>(null, new[] { 1 }));
			Assert.Throws<ArgumentNullException>(() => new NullClause<Entry, int>(null, true));
		}

		[Test]
		public void NaryNodesRejectANullChild()
		{
			var children = new FilterClause<Entry>[] { Columns.Level().Equal(1), null };

			Assert.Throws<ArgumentException>(() => new AndClause<Entry>(children));
			Assert.Throws<ArgumentException>(() => new OrClause<Entry>(children));
		}

		[Test]
		public void AcceptRejectsANullVisitor()
		{
			var level = Columns.Level();
			var name = Columns.Name();

			Assert.Throws<ArgumentNullException>(() => new AndClause<Entry>(Array.Empty<FilterClause<Entry>>()).Accept(null));
			Assert.Throws<ArgumentNullException>(() => new OrClause<Entry>(Array.Empty<FilterClause<Entry>>()).Accept(null));
			Assert.Throws<ArgumentNullException>(() => new NotClause<Entry>(level.Equal(1)).Accept(null));
			Assert.Throws<ArgumentNullException>(() => level.Equal(1).Accept(null));
			Assert.Throws<ArgumentNullException>(() => name.Contains("a").Accept(null));
			Assert.Throws<ArgumentNullException>(() => level.In(1).Accept(null));
			Assert.Throws<ArgumentNullException>(() => level.IsNull().Accept(null));
		}
	}

	[TestFixture]
	public class PredicateVisitorTests
	{
		private static Func<Entry, bool> Compile(FilterClause<Entry> clause) =>
			PredicateVisitor<Entry>.Compile(clause);

		[Test]
		public void CompileRejectsANullClause()
		{
			Assert.Throws<ArgumentNullException>(() => Compile(null));
		}

		[TestCase(CompareOp.Equal, 5, true)]
		[TestCase(CompareOp.Equal, 6, false)]
		[TestCase(CompareOp.NotEqual, 5, false)]
		[TestCase(CompareOp.NotEqual, 6, true)]
		[TestCase(CompareOp.Less, 6, true)]
		[TestCase(CompareOp.Less, 5, false)]
		[TestCase(CompareOp.LessOrEqual, 5, true)]
		[TestCase(CompareOp.LessOrEqual, 4, false)]
		[TestCase(CompareOp.Greater, 4, true)]
		[TestCase(CompareOp.Greater, 5, false)]
		[TestCase(CompareOp.GreaterOrEqual, 5, true)]
		[TestCase(CompareOp.GreaterOrEqual, 6, false)]
		public void EveryCompareOperatorIsApplied(CompareOp op, int bound, bool expected)
		{
			var clause = new CompareClause<Entry, int>(Columns.Level(), op, bound);

			Assert.AreEqual(expected, Compile(clause)(Columns.Row(level: 5)));
		}

		[Test]
		public void AnUnknownCompareOperatorIsRejected()
		{
			var clause = new CompareClause<Entry, int>(Columns.Level(), (CompareOp)99, 1);

			Assert.Throws<ArgumentOutOfRangeException>(() => Compile(clause));
		}

		[Test]
		public void NullableValuesOrderWithNullLowest()
		{
			var greater = Compile(Columns.Score().Greater(null));

			Assert.IsTrue(greater(Columns.Row(score: 0)), "any value outranks null");
			Assert.IsFalse(greater(Columns.Row(score: null)));
		}

		[Test]
		public void EqualityWorksForATypeWithNoOrdering()
		{
			var equal = Compile(Columns.TagColumn().Equal(new Tag { Id = 7 }));

			Assert.IsTrue(equal(Columns.Row(tag: 7)));
			Assert.IsFalse(equal(Columns.Row(tag: 8)));
		}

		[Test]
		public void OrderingATypeWithNoOrderingThrowsWhenItRuns()
		{
			var less = Compile(Columns.TagColumn().Less(new Tag { Id = 7 }));

			Assert.Throws<ArgumentException>(() => less(Columns.Row(tag: 1)),
				"the failure must surface at evaluation, not compilation");
		}

		[TestCase(TextOp.Contains, "oat", true)]
		[TestCase(TextOp.Contains, "zzz", false)]
		[TestCase(TextOp.StartsWith, "the", true)]
		[TestCase(TextOp.StartsWith, "boat", false)]
		[TestCase(TextOp.EndsWith, "boat", true)]
		[TestCase(TextOp.EndsWith, "the", false)]
		[TestCase(TextOp.Equals, "the boat", true)]
		[TestCase(TextOp.Equals, "boat", false)]
		public void EveryTextOperatorIsApplied(TextOp op, string value, bool expected)
		{
			var clause = new TextClause<Entry>(Columns.Name(), op, value, StringComparison.OrdinalIgnoreCase);

			Assert.AreEqual(expected, Compile(clause)(Columns.Row("The Boat")),
				"the default comparison is case-insensitive here");
		}

		[Test]
		public void AnUnknownTextOperatorIsRejected()
		{
			var clause = new TextClause<Entry>(Columns.Name(), (TextOp)99, "a", StringComparison.Ordinal);

			Assert.Throws<ArgumentOutOfRangeException>(() => Compile(clause));
		}

		[Test]
		public void AClauseComparisonOverridesTheColumnDefault()
		{
			var ordinalColumn = TableColumn.Text<Entry>("Name", e => e.Name,
				comparison: StringComparison.Ordinal);

			var byColumn = Compile(ordinalColumn.Contains("BOAT"));
			var overridden = Compile(ordinalColumn.Contains("BOAT", StringComparison.OrdinalIgnoreCase));

			Assert.IsFalse(byColumn(Columns.Row("the boat")));
			Assert.IsTrue(overridden(Columns.Row("the boat")));
		}

		[Test]
		public void AClauseResolvesItsComparisonAtConstruction()
		{
			// A captured clause has to mean the same thing wherever it is replayed, so changing the column
			// afterwards must not retune clauses already built from it.
			var column = TableColumn.Text<Entry>("Name", e => e.Name);
			var clause = (TextClause<Entry>)column.Contains("BOAT");

			column.Comparison = StringComparison.Ordinal;

			Assert.AreEqual(StringComparison.OrdinalIgnoreCase, clause.Comparison);
			Assert.IsTrue(Compile(clause)(Columns.Row("the boat")));
		}

		[Test]
		public void ANullCellValueMatchesNoTextOperator()
		{
			var row = Columns.Row(null);

			Assert.IsFalse(Compile(Columns.Name().Contains(string.Empty))(row));
			Assert.IsFalse(Compile(Columns.Name().StartsWith(string.Empty))(row));
			Assert.IsFalse(Compile(Columns.Name().EndsWith(string.Empty))(row));
			Assert.IsFalse(Compile(Columns.Name().Equal(string.Empty))(row));
		}

		[Test]
		public void OneExpressionMayMixAComparisonPerNode()
		{
			// (name ILIKE '%potato%' OR name <> 'ABc' OR name LIKE 'Banana%' OR name = 'baNaNa')
			// Every text node carries its own comparison, so case sensitivity varies term by term inside
			// one disjunction. Negation is NotClause's job - there is no NotEquals text operator.
			var name = TableColumn.Text<Entry>("Name", e => e.Name);

			var clause =
				name.Contains("potato", StringComparison.OrdinalIgnoreCase)
				| !name.Equal("ABc", StringComparison.Ordinal)
				| name.StartsWith("Banana", StringComparison.Ordinal)
				| name.Equal("baNaNa", StringComparison.Ordinal);

			var or = (OrClause<Entry>)clause;
			Assert.AreEqual(4, or.Children.Count, "the disjunction must flatten to four terms");
			Assert.AreEqual(StringComparison.OrdinalIgnoreCase, ((TextClause<Entry>)or.Children[0]).Comparison);
			Assert.AreEqual(StringComparison.Ordinal,
				((TextClause<Entry>)((NotClause<Entry>)or.Children[1]).Inner).Comparison);
			Assert.AreEqual(StringComparison.Ordinal, ((TextClause<Entry>)or.Children[2]).Comparison);
			Assert.AreEqual(StringComparison.Ordinal, ((TextClause<Entry>)or.Children[3]).Comparison);

			var matches = Compile(clause);

			Assert.IsTrue(matches(Columns.Row("Mashed POTATO")), "case-insensitive contains");
			Assert.IsTrue(matches(Columns.Row("Banana bread")), "case-sensitive starts-with");
			Assert.IsTrue(matches(Columns.Row("baNaNa")), "case-sensitive equals");
			Assert.IsTrue(matches(Columns.Row("abc")), "case-sensitive not-equals: 'abc' is not 'ABc'");
			Assert.IsFalse(matches(Columns.Row("ABc")),
				"the only row excluded is the one every term rejects");
		}

		[Test]
		public void ACaseSensitiveTermDoesNotLeakIntoItsNeighbours()
		{
			var name = TableColumn.Text<Entry>("Name", e => e.Name);

			var sensitive = Compile(name.StartsWith("Banana", StringComparison.Ordinal));
			var insensitive = Compile(name.StartsWith("Banana", StringComparison.OrdinalIgnoreCase));

			Assert.IsFalse(sensitive(Columns.Row("banana bread")));
			Assert.IsTrue(insensitive(Columns.Row("banana bread")));
		}

		[Test]
		public void ATextColumnsEqualHonoursItsComparison()
		{
			// The base Equal is ordinal, which for a text column would sit next to a comparison-aware
			// equality under a less obvious name - so a text column overrides it instead.
			var insensitive = Compile(Columns.Name().Equal("the boat"));
			var sensitive = Compile(Columns.Name().Equal("the boat", StringComparison.Ordinal));

			Assert.IsTrue(insensitive(Columns.Row("The Boat")));
			Assert.IsFalse(sensitive(Columns.Row("The Boat")));
		}

		[Test]
		public void ATextColumnsEqualProducesATextNodeEvenThroughTheBaseType()
		{
			// Virtual, not shadowed: a base-typed reference must not quietly fall back to ordinal.
			TableColumn<Entry, string> asBase = Columns.Name();

			var clause = asBase.Equal("the boat");

			Assert.IsInstanceOf<TextClause<Entry>>(clause);
			Assert.AreEqual(StringComparison.OrdinalIgnoreCase, ((TextClause<Entry>)clause).Comparison);
		}

		[Test]
		public void ATextColumnsNotEqualIsTheNegationOfItsEqual()
		{
			var notEqual = Compile(Columns.Name().NotEqual("the boat"));

			Assert.IsFalse(notEqual(Columns.Row("The Boat")), "the column's comparison applies here too");
			Assert.IsTrue(notEqual(Columns.Row("the ship")));
		}

		[Test]
		public void ANumberColumnsEqualStaysOnTheGenericComparePath()
		{
			var clause = Columns.Level().Equal(3);

			Assert.IsInstanceOf<CompareClause<Entry, int>>(clause);
		}

		[Test]
		public void MembershipMatchesAnyListedValue()
		{
			var clause = Compile(Columns.Level().In(2, 4, 6));

			Assert.IsTrue(clause(Columns.Row(level: 4)));
			Assert.IsFalse(clause(Columns.Row(level: 5)));
		}

		[Test]
		public void MembershipOfAnEmptySetMatchesNothing()
		{
			var clause = Compile(Columns.Level().In());

			Assert.IsFalse(clause(Columns.Row(level: 0)));
		}

		[Test]
		public void MembershipHandlesNullValues()
		{
			var clause = Compile(Columns.Score().In(null, 3));

			Assert.IsTrue(clause(Columns.Row(score: null)));
			Assert.IsTrue(clause(Columns.Row(score: 3)));
			Assert.IsFalse(clause(Columns.Row(score: 4)));
		}

		[Test]
		public void NullTestsFollowNullability()
		{
			var isNull = Compile(Columns.Score().IsNull());
			var isNotNull = Compile(Columns.Score().IsNotNull());

			Assert.IsTrue(isNull(Columns.Row(score: null)));
			Assert.IsFalse(isNull(Columns.Row(score: 0)));
			Assert.IsFalse(isNotNull(Columns.Row(score: null)));
			Assert.IsTrue(isNotNull(Columns.Row(score: 0)));
		}

		[Test]
		public void NullTestsOnANonNullableColumnAreConstant()
		{
			var isNull = Compile(Columns.Level().IsNull());
			var isNotNull = Compile(Columns.Level().IsNotNull());

			Assert.IsFalse(isNull(Columns.Row(level: 0)), "an int column is never null, not 'null when zero'");
			Assert.IsTrue(isNotNull(Columns.Row(level: 0)));
		}

		[Test]
		public void AnEmptyConjunctionIsTrueAndAnEmptyDisjunctionIsFalse()
		{
			var row = Columns.Row();

			Assert.IsTrue(Compile(new AndClause<Entry>(Array.Empty<FilterClause<Entry>>()))(row));
			Assert.IsFalse(Compile(new OrClause<Entry>(Array.Empty<FilterClause<Entry>>()))(row));
		}

		[Test]
		public void ConjunctionRequiresEveryChild()
		{
			var clause = Compile(Columns.Level().GreaterOrEqual(3) & Columns.Name().Contains("boat"));

			Assert.IsTrue(clause(Columns.Row("the boat", 3)));
			Assert.IsFalse(clause(Columns.Row("the boat", 2)));
			Assert.IsFalse(clause(Columns.Row("the ship", 3)));
		}

		[Test]
		public void DisjunctionRequiresOneChild()
		{
			var clause = Compile(Columns.Level().GreaterOrEqual(3) | Columns.Flagged().IsTrue());

			Assert.IsTrue(clause(Columns.Row(level: 3)));
			Assert.IsTrue(clause(Columns.Row(level: 0, flagged: true)));
			Assert.IsFalse(clause(Columns.Row(level: 0)));
		}

		[Test]
		public void NegationInverts()
		{
			var clause = Compile(!Columns.Flagged().IsTrue());

			Assert.IsTrue(clause(Columns.Row(flagged: false)));
			Assert.IsFalse(clause(Columns.Row(flagged: true)));
		}

		[Test]
		public void TheReferenceExpressionCompilesAndDiscriminates()
		{
			var name = Columns.Name();
			var level = Columns.Level();
			var flagged = Columns.Flagged();

			var clause = Compile((level.GreaterOrEqual(3) & name.Contains("boat")) | flagged.IsTrue());

			Assert.IsTrue(clause(Columns.Row("the boat", 3)));
			Assert.IsTrue(clause(Columns.Row("anything", 0, flagged: true)));
			Assert.IsFalse(clause(Columns.Row("the boat", 2)));
			Assert.IsFalse(clause(Columns.Row("the ship", 9)));
		}

		[Test]
		public void DeeplyNestedTreesEvaluateInOrder()
		{
			var level = Columns.Level();
			var clause = Compile(!(level.Less(2) | level.Greater(8)) & !level.Equal(5));

			Assert.IsTrue(clause(Columns.Row(level: 4)));
			Assert.IsFalse(clause(Columns.Row(level: 5)));
			Assert.IsFalse(clause(Columns.Row(level: 1)));
			Assert.IsFalse(clause(Columns.Row(level: 9)));
		}

		[Test]
		public void VisitMethodsRejectNullArguments()
		{
			var visitor = new PredicateVisitor<Entry>();

			Assert.Throws<ArgumentNullException>(() => visitor.VisitAnd(null));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitOr(null));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitNot(null));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitCompare<int>(null, CompareOp.Equal, 1));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitText(null, TextOp.Contains, "a", StringComparison.Ordinal));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitText(Columns.Name(), TextOp.Contains, null, StringComparison.Ordinal));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitIn<int>(null, CompareOp.Equal, new[] { 1 }));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitIn(Columns.Level(), CompareOp.Equal, null));
			Assert.Throws<ArgumentNullException>(
				() => visitor.VisitTextIn(null, TextOp.Contains, new[] { "a" }, StringComparison.Ordinal));
			Assert.Throws<ArgumentNullException>(
				() => visitor.VisitTextIn(Columns.Name(), TextOp.Contains, null, StringComparison.Ordinal));
			Assert.Throws<ArgumentNullException>(() => visitor.VisitNull<int>(null, true));
		}

		/// <summary>
		/// A text column orders by the comparison it matches by. Ordering went through
		/// <c>Comparer&lt;string&gt;.Default</c>, which is the machine's current culture, while every
		/// other test on the column honoured <see cref="TextColumn{T}.Comparison"/>.
		/// </summary>
		/// <remarks>
		/// "a" against "B" is the pair that tells the comparisons apart: ordinally 'a' (97) outranks 'B'
		/// (66), while every case-insensitive comparison folds first and orders them alphabetically. A
		/// culture-ordered column answers the second way whatever it was asked for, which is the bug.
		/// </remarks>
		[Test]
		public void ATextColumnOrdersByTheComparisonItMatchesBy()
		{
			var name = Columns.Name();

			// OrdinalIgnoreCase by default, which both halves honour.
			Assert.IsTrue(PredicateVisitor<Entry>.Compile(name.Equal("boat"))(Columns.Row("BOAT")),
				"equality stopped honouring the column");
			Assert.IsTrue(PredicateVisitor<Entry>.Compile(name.Less("B"))(Columns.Row("a")));

			name.Comparison = StringComparison.Ordinal;
			Assert.IsFalse(PredicateVisitor<Entry>.Compile(name.Less("B"))(Columns.Row("a")),
				"ordered alphabetically, where the column asked for ordinal");

			name.Comparison = StringComparison.InvariantCultureIgnoreCase;
			Assert.IsTrue(PredicateVisitor<Entry>.Compile(name.Less("B"))(Columns.Row("a")));
		}

		/// <summary>A value type with no string in sight is unaffected by any of it.</summary>
		[Test]
		public void ANonStringColumnKeepsItsOwnDefaultComparer()
		{
			var level = Columns.Level();

			Assert.IsTrue(PredicateVisitor<Entry>.Compile(level.Equal(5))(Columns.Row(level: 5)));
			Assert.IsTrue(PredicateVisitor<Entry>.Compile(level.Less(5))(Columns.Row(level: 4)));
		}

		/// <summary>Equality over a set is the classic membership test.</summary>
		[Test]
		public void ASetMatchesAnyOfItsValuesByEquality()
		{
			var match = PredicateVisitor<Entry>.Compile(Columns.Level().In(2, 4, 6));

			Assert.IsTrue(match(Columns.Row(level: 4)));
			Assert.IsFalse(match(Columns.Row(level: 5)));
		}

		/// <summary>
		/// A set carries its operator, so it means "any value satisfies this" rather than equality alone.
		/// </summary>
		[Test]
		public void ASetAppliesTheOperatorItCarries()
		{
			var level = Columns.Level();

			var below = PredicateVisitor<Entry>.Compile(level.AnyOf(CompareOp.Less, 3, 10));
			var above = PredicateVisitor<Entry>.Compile(level.AnyOf(CompareOp.Greater, 3, 10));

			Assert.IsTrue(below(Columns.Row(level: 5)), "5 is below one of them");
			Assert.IsFalse(below(Columns.Row(level: 20)));
			Assert.IsTrue(above(Columns.Row(level: 5)), "5 is above one of them");
			Assert.IsFalse(above(Columns.Row(level: 1)));
		}

		/// <summary>A text set tests each value with the column's comparison.</summary>
		[Test]
		public void ATextSetMatchesAnyOfItsValues()
		{
			var name = Columns.Name();

			var any = PredicateVisitor<Entry>.Compile(name.ContainsAny("boa", "cart"));

			Assert.IsTrue(any(Columns.Row("The BOAT")), "the column ignores case, so this one matches");
			Assert.IsTrue(any(Columns.Row("A cartload")));
			Assert.IsFalse(any(Columns.Row("Nothing here")));
		}

		/// <summary>A text set honours a comparison it is given over the column's own.</summary>
		[Test]
		public void ATextSetTakesTheComparisonItIsGiven()
		{
			var name = Columns.Name();

			var sensitive = PredicateVisitor<Entry>.Compile(
				name.AnyOf(TextOp.StartsWith, new[] { "The" }, StringComparison.Ordinal));

			Assert.IsTrue(sensitive(Columns.Row("The Boat")));
			Assert.IsFalse(sensitive(Columns.Row("the boat")));
		}

		/// <summary>An empty set matches nothing, whichever operator it carries.</summary>
		[Test]
		public void AnEmptySetMatchesNothing()
		{
			var empty = PredicateVisitor<Entry>.Compile(Columns.Level().In());
			var emptyText = PredicateVisitor<Entry>.Compile(Columns.Name().ContainsAny());

			Assert.IsFalse(empty(Columns.Row(level: 0)));
			Assert.IsFalse(emptyText(Columns.Row("anything")));
		}

		/// <summary>
		/// A column says whether null means anything for it, which is what decides whether a pane offers
		/// a null test at all.
		/// </summary>
		[Test]
		public void AColumnSaysWhetherItCanHoldNull()
		{
			Assert.IsFalse(Columns.Level().AllowsNull, "an int column cannot");
			Assert.IsTrue(Columns.Score().AllowsNull, "a nullable int column can");
			Assert.IsTrue(Columns.Name().AllowsNull, "a text column can");
		}

		/// <summary>The escape hatch runs in memory, which is the only place a delegate can run.</summary>
		[Test]
		public void AnArbitraryTestRunsInMemory()
		{
			var name = Columns.Name();
			var vowel = name.Matches(
				value => value.Length > 0 && "aeiouAEIOU".IndexOf(value[0]) >= 0,
				"starts with a vowel");

			var match = PredicateVisitor<Entry>.Compile(vowel);

			Assert.IsTrue(match(Columns.Row("Anvil")));
			Assert.IsFalse(match(Columns.Row("Boat")));
			Assert.AreSame(name, vowel.TargetColumn, "the column it reads is not findable");
			Assert.AreEqual("starts with a vowel", ((PredicateClause<Entry>)vowel).Description);
		}

		/// <summary>
		/// It composes like any other clause, so a tree holding one still works wherever it can run.
		/// </summary>
		[Test]
		public void AnArbitraryTestComposesWithTheRest()
		{
			var name = Columns.Name();
			var level = Columns.Level();

			var match = PredicateVisitor<Entry>.Compile(
				name.Matches(value => value.StartsWith("A")) & level.Greater(3));

			Assert.IsTrue(match(Columns.Row("Anvil", 5)));
			Assert.IsFalse(match(Columns.Row("Anvil", 1)));
			Assert.IsFalse(match(Columns.Row("Boat", 5)));
		}

		[Test]
		public void AnArbitraryTestNeedsATest()
		{
			Assert.Throws<ArgumentNullException>(() => Columns.Level().Matches(null));
			Assert.Throws<ArgumentNullException>(() => new PredicateClause<Entry>(null));
			Assert.Throws<ArgumentNullException>(
				() => new PredicateVisitor<Entry>().VisitPredicate(null));
		}
	}
}
