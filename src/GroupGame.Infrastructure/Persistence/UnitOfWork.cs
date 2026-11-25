using System.Data.Common;
using GroupGame.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace GroupGame.Infrastructure.Persistence;

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly GroupGameDbContext _db;

    public UnitOfWork(GroupGameDbContext db) => _db = db;

    public async Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        return new EfTransaction(transaction);
    }

    /// <summary>
    /// Transaction-scoped advisory lock keyed by the game id: serialises concurrent join/leave
    /// operations for the same game without table-level locks.
    /// </summary>
    public async Task AcquireGameLockAsync(Guid gameId, CancellationToken cancellationToken = default)
    {
        var key = BitConverter.ToInt64(gameId.ToByteArray(), 0);
        await _db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { key },
            cancellationToken);
    }

    public async Task<int> ExecuteSqlAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null,
        CancellationToken cancellationToken = default)
    {
        if (parameters is null || parameters.Count == 0)
        {
            return await _db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
        }

        var args = parameters
            .Select(p => (object)new NpgsqlParameter(p.Key, p.Value ?? DBNull.Value))
            .ToArray();
        return await _db.Database.ExecuteSqlRawAsync(sql, args, cancellationToken);
    }

    private sealed class EfTransaction : ITransaction
    {
        private readonly IDbContextTransaction _transaction;
        private bool _completed;

        public EfTransaction(IDbContextTransaction transaction) => _transaction = transaction;

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            await _transaction.CommitAsync(cancellationToken);
            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            await _transaction.RollbackAsync(cancellationToken);
            _completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                try
                {
                    await _transaction.RollbackAsync();
                }
                catch (Exception)
                {
                    // The connection may already be gone (client aborted); nothing to roll back.
                }
            }

            await _transaction.DisposeAsync();
        }
    }
}
