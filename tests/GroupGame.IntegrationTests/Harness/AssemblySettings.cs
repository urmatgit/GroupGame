// Integration tests hit the same PostgreSQL database from one assembly, so they must not run in
// parallel: each test resets the schema and the database has no per-test isolation otherwise.
// This switches xUnit to sequential execution for the whole integration test assembly.
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]
