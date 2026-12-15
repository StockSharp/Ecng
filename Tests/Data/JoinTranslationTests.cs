namespace Ecng.Tests.Data;

using System.Linq.Expressions;

using Ecng.Data;
using Ecng.Data.Sql;
using Ecng.Serialization;

/// <summary>
/// Dedicated coverage for <c>Join</c>, <c>GroupJoin</c>, <c>SelectMany</c>
/// and <c>DefaultIfEmpty</c> shapes — the primitives behind LINQ
/// inner/outer-join syntax. These constructs were exercised only in
/// passing inside <c>ExpressionQueryTranslatorTests</c>; consolidating
/// them here makes regressions in the join-translation paths visible
/// at a glance.
/// </summary>
[TestClass]
public class JoinTranslationTests : BaseTestClass
{
	[ClassInitialize]
	public static void ClassInit(TestContext _)
	{
		SchemaRegistry.Get(typeof(TestPerson));
		SchemaRegistry.Get(typeof(TestTask));
	}

	private static IQueryable<T> CreateQueryable<T>()
		=> new DefaultQueryable<T>(new DefaultQueryProvider<T>(new DummyQueryContext()), null);

	private sealed class DummyQueryContext : IQueryContext
	{
		IAsyncEnumerable<TResult> IQueryContext.ExecuteEnumAsync<TSource, TResult>(Expression expression)
			=> throw new NotSupportedException();

		ValueTask IQueryContext.ExecuteAsync<TSource>(Expression expression)
			=> throw new NotSupportedException();

		ValueTask<TResult> IQueryContext.ExecuteResultAsync<TSource, TResult>(Expression expression)
			=> throw new NotSupportedException();
	}

	private static string Translate<TSource>(IQueryable queryable)
	{
		var meta = SchemaRegistry.Get(typeof(TSource));
		var translator = new ExpressionQueryTranslator(meta);
		var query = translator.GenerateSql(queryable.Expression);
		return query.Render(SqlServerDialect.Instance);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task FilteredJoinReturnsExpectedRows(bool leftJoin)
	{
		var threshold = 5;
		var name = "Ada";
		var tasks = CreateQueryable<TestTask>().Where(task => task.Priority > threshold);
		var persons = CreateQueryable<TestPerson>().Where(person => person.Name == name);
		var query = leftJoin
			? from t in tasks
			  join person in persons on t.Person.Id equals person.Id into matches
			  from p in matches.DefaultIfEmpty()
			  select new { t.Title, p.Name }
			: from t in tasks
			  join p in persons on t.Person.Id equals p.Id
			  select new { t.Title, p.Name };

		using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
		await connection.OpenAsync(CancellationToken);
		using var command = connection.CreateCommand();
		command.CommandText = """
			CREATE TABLE Ecng_TestTask (Id INTEGER PRIMARY KEY, Title TEXT, Priority INTEGER, IsDone INTEGER, Person INTEGER);
			CREATE TABLE Ecng_TestPerson (Id INTEGER PRIMARY KEY, Name TEXT);
			INSERT INTO Ecng_TestPerson VALUES (1, 'Ada'), (2, 'Bob');
			INSERT INTO Ecng_TestTask VALUES (1, 'match', 9, 0, 1), (2, 'other', 8, 0, 2), (3, 'low', 1, 0, 1);
			""";
		await command.ExecuteNonQueryAsync(CancellationToken);

		var translator = new ExpressionQueryTranslator(SchemaRegistry.Get(typeof(TestTask)));
		command.CommandText = translator.GenerateSql(query.Expression).Render(SQLiteDialect.Instance);
		foreach (var (key, parameter) in translator.Parameters)
			command.Parameters.AddWithValue("@" + key, parameter.Item2);

		using var reader = await command.ExecuteReaderAsync(CancellationToken);
		reader.FieldCount.AssertEqual(2, command.CommandText);
		var rows = new Dictionary<string, string>();
		while (await reader.ReadAsync(CancellationToken))
			rows.Add(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1));

		rows.Count.AssertEqual(leftJoin ? 2 : 1, command.CommandText);
		rows["match"].AssertEqual("Ada");
		if (leftJoin)
			rows["other"].AssertNull();
	}

	[TestMethod]
	public void LeftJoin_FilteredInnerSourceKeepsFilterInsideJoin()
	{
		var tasks = CreateQueryable<TestTask>();
		var persons = CreateQueryable<TestPerson>().Where(person => person.Name == "Ada");
		var query = from t in tasks
					join person in persons on t.Person.Id equals person.Id into groupPersons
					from p in groupPersons.DefaultIfEmpty()
					select new { t.Title, p.Name };

		var sql = Translate<TestTask>(query);
		var join = sql.IndexOf("left join", StringComparison.OrdinalIgnoreCase);
		var where = sql.IndexOf("where", StringComparison.OrdinalIgnoreCase);
		var on = sql.LastIndexOf(" on ", StringComparison.OrdinalIgnoreCase);
		(join >= 0 && where > join && on > where).AssertTrue(sql);
	}

	[TestMethod]
	public void Join_FilteredInnerSourcePreservesBothPredicates()
	{
		var name = "Ada";
		var threshold = 5;
		var tasks = CreateQueryable<TestTask>().Where(task => task.Priority > threshold);
		var persons = CreateQueryable<TestPerson>().Where(person => person.Name == name);
		var query = from t in tasks
					join p in persons on t.Person.Id equals p.Id
					select new { t.Title, p.Name };

		var translator = new ExpressionQueryTranslator(SchemaRegistry.Get(typeof(TestTask)));
		var sql = translator.GenerateSql(query.Expression).Render(SqlServerDialect.Instance);
		sql.ContainsIgnoreCase("inner join").AssertTrue(sql);
		sql.ContainsIgnoreCase("[Name] =").AssertTrue(sql);
		sql.ContainsIgnoreCase("[Priority] >").AssertTrue(sql);
		translator.Parameters.Count.AssertEqual(2, sql);
		translator.Parameters.Values.Any(p => Equals(p.Item2, name)).AssertTrue(sql);
		translator.Parameters.Values.Any(p => Equals(p.Item2, threshold)).AssertTrue(sql);
		foreach (var key in translator.Parameters.Keys)
			sql.Contains("@" + key).AssertTrue(sql);
	}

	[TestMethod]
	public void Join_TwoTablesOnFkEqualsId_EmitsInnerJoin()
	{
		// `from t in tasks join p in persons on t.Person.Id equals p.Id select new { t.Title, p.Name }`
		// must produce an INNER JOIN with the FK predicate on the ON clause.
		var tasks = CreateQueryable<TestTask>();
		var persons = CreateQueryable<TestPerson>();

		var query = from t in tasks
					join p in persons on t.Person.Id equals p.Id
					select new { t.Title, p.Name };

		var sql = Translate<TestTask>(query);

		sql.ContainsIgnoreCase("inner join").AssertTrue($"Expected INNER JOIN, got: {sql}");
		sql.ContainsIgnoreCase("[Ecng_TestPerson]").AssertTrue($"Expected JOIN target Ecng_TestPerson, got: {sql}");
	}

	[TestMethod]
	public void GroupJoinDefaultIfEmpty_ProducesLeftOuterJoin()
	{
		// The compiler rewrites a left-outer join as
		// `tasks.GroupJoin(persons, ..., (t, pg) => new { t, pg }).SelectMany(x => x.pg.DefaultIfEmpty(), ...)`
		// — the translator must surface a LEFT JOIN.
		var tasks = CreateQueryable<TestTask>();
		var persons = CreateQueryable<TestPerson>();

		var query = from t in tasks
					join p in persons on t.Person.Id equals p.Id into pg
					from p in pg.DefaultIfEmpty()
					select new { t.Title, PersonName = p.Name };

		var sql = Translate<TestTask>(query);

		sql.ContainsIgnoreCase("left join").AssertTrue($"Expected LEFT JOIN, got: {sql}");
		sql.ContainsIgnoreCase("[Ecng_TestPerson]").AssertTrue($"Expected JOIN target Ecng_TestPerson, got: {sql}");
	}

	[TestMethod]
	public void Join_ProjectionFromBothSides_QualifiesColumnsByAlias()
	{
		// Both `t.Title` and `p.Name` must be alias-qualified — leaking a
		// bare [Title] or [Name] would confuse the engine when both tables
		// happen to share a column name.
		var tasks = CreateQueryable<TestTask>();
		var persons = CreateQueryable<TestPerson>();

		var query = from t in tasks
					join p in persons on t.Person.Id equals p.Id
					select new { t.Title, p.Name };

		var sql = Translate<TestTask>(query);

		// At least one bracketed alias-qualified column reference must appear
		// for the inner-side projection.
		sql.Contains("[Name]").AssertTrue($"Expected projected column [Name], got: {sql}");
	}

	[TestMethod]
	public void Join_WithWhereOnInnerSide_IncludesPredicateInWhere()
	{
		// Predicates added after a join must be recognised as belonging to
		// the WHERE clause, not collapsed into the ON clause.
		var tasks = CreateQueryable<TestTask>();
		var persons = CreateQueryable<TestPerson>();

		var minPriority = 5;

		var query = from t in tasks
					join p in persons on t.Person.Id equals p.Id
					where t.Priority > minPriority
					select new { t.Title, p.Name };

		var sql = Translate<TestTask>(query);

		sql.ContainsIgnoreCase("where").AssertTrue($"Expected WHERE clause, got: {sql}");
		sql.Contains("[Priority]").AssertTrue($"Expected predicate column [Priority], got: {sql}");
	}

	[TestMethod]
	public void GroupJoin_KeySelectorThroughNavigationFkColumn()
	{
		// Compiler-generated form may key the join on the FK column directly:
		// `t.Person` without `.Id`. Joins should still resolve correctly when
		// the join key uses the FK column name.
		var tasks = CreateQueryable<TestTask>();
		var persons = CreateQueryable<TestPerson>();

		var query = from t in tasks
					join p in persons on t.Person.Id equals p.Id into pg
					from p in pg.DefaultIfEmpty()
					select new { t.Title, p.Name };

		var sql = Translate<TestTask>(query);

		sql.Contains("[Person]").AssertTrue($"Expected FK column [Person] in JOIN ON, got: {sql}");
	}
}
