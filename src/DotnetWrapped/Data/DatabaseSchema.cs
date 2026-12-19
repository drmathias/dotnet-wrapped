using Microsoft.EntityFrameworkCore;

namespace DotnetWrapped.Data;

public static class DatabaseSchema
{
    public static async Task EnsureCreatedAsync(WrappedDbContext database, CancellationToken cancellationToken)
    {
        await database.Database.EnsureCreatedAsync(cancellationToken);

        string[] statements =
        [
            """
            CREATE TABLE IF NOT EXISTS "SurvivalSnapshots" (
                "RepositoryId" INTEGER NOT NULL CONSTRAINT "PK_SurvivalSnapshots" PRIMARY KEY,
                "HeadSha" TEXT NOT NULL,
                "AnalyzedAtUtc" TEXT NOT NULL,
                CONSTRAINT "FK_SurvivalSnapshots_Repositories_RepositoryId" FOREIGN KEY ("RepositoryId") REFERENCES "Repositories" ("Id") ON DELETE CASCADE
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS "FileBlames" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_FileBlames" PRIMARY KEY AUTOINCREMENT,
                "RepositoryId" INTEGER NOT NULL,
                "Path" TEXT NOT NULL,
                "BlobSha" TEXT NOT NULL,
                CONSTRAINT "FK_FileBlames_Repositories_RepositoryId" FOREIGN KEY ("RepositoryId") REFERENCES "Repositories" ("Id") ON DELETE CASCADE
            );
            """,
            """
            CREATE TABLE IF NOT EXISTS "FileBlameLines" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_FileBlameLines" PRIMARY KEY AUTOINCREMENT,
                "FileBlameId" INTEGER NOT NULL,
                "CommitSha" TEXT NOT NULL,
                "Lines" INTEGER NOT NULL,
                CONSTRAINT "FK_FileBlameLines_FileBlames_FileBlameId" FOREIGN KEY ("FileBlameId") REFERENCES "FileBlames" ("Id") ON DELETE CASCADE
            );
            """,
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FileBlames_RepositoryId_Path_BlobSha"
                ON "FileBlames" ("RepositoryId", "Path", "BlobSha");
            """,
            """
            CREATE INDEX IF NOT EXISTS "IX_FileBlameLines_FileBlameId"
                ON "FileBlameLines" ("FileBlameId");
            """,
            """
            CREATE INDEX IF NOT EXISTS "IX_FileBlameLines_CommitSha"
                ON "FileBlameLines" ("CommitSha");
            """,
        ];

        foreach (var statement in statements)
        {
            await database.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        }
    }
}
