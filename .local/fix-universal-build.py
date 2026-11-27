from pathlib import Path
root = Path(r"C:\Git\My\GroupGame")

# endpoint generic dispatcher
p = root / "src/GroupGame.Api/Endpoints/Games/GamesEndpoints.cs"
text = p.read_text(encoding="utf-8")
text = text.replace("""                    var url = await dispatcher.SendAsync(
                        new UpdateGamePhotoCommand(id, stream, file.Length, file.FileName, file.ContentType),
                        cancellationToken);""",
"""                    var url = await dispatcher.SendAsync<UpdateGamePhotoCommand, string>(
                        new UpdateGamePhotoCommand(id, stream, file.Length, file.FileName, file.ContentType),
                        cancellationToken);""")
p.write_text(text, encoding="utf-8")
print("OK endpoint generic")

# initializer helper: insert before final class closing brace (last '}')
p2 = root / "src/GroupGame.Api/Seed/DatabaseInitializer.cs"
text = p2.read_text(encoding="utf-8")
helper = """    /// <summary>
    /// Универсальные категории платформы (не только спорт): пикники/отдых и встречи/обсуждения.
    /// Добавляются идемпотентно и для существующих БД (демо-сид при наличии пользователей не запускается).
    /// </summary>
    private static async Task EnsureActivityCategoriesAsync(GroupGameDbContext db, ILogger logger)
    {
        var categories = new[]
        {
            (Code: "picnic", Name: "Пикник и отдых", SortOrder: 4,
                Description: "Пикники, выезды на природу, отдых компанией"),
            (Code: "meetup", Name: "Встречи и обсуждения", SortOrder: 5,
                Description: "Встречи, обсуждения, настольные игры и другие активности")
        };
        var added = false;
        foreach (var category in categories)
        {
            if (await db.Sports.AnyAsync(sport => sport.Code == category.Code)) continue;
            db.Sports.Add(new Sport
            {
                Code = category.Code,
                Name = category.Name,
                Description = category.Description,
                IconName = category.Code,
                SortOrder = category.SortOrder,
                IsActive = true
            });
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync();
            logger.LogInformation("Добавлены универсальные категории активностей (пикник, встречи)");
        }
    }

"""
if "private static async Task EnsureActivityCategoriesAsync" not in text:
    idx = text.rstrip().rfind("}")
    text = text[:idx] + helper + text[idx:]
    p2.write_text(text, encoding="utf-8")
    print("OK helper inserted")
else:
    print("helper already exists")