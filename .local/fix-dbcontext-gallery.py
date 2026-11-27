from pathlib import Path
p = Path(r"C:\Git\My\GroupGame\src\GroupGame.Infrastructure\Persistence\GroupGameDbContext.cs")
text = p.read_text(encoding="utf-8")
text = text.replace("    public DbSet<GameParticipant> GameParticipants => Set<GameParticipant>();", "    public DbSet<GameParticipant> GameParticipants => Set<GameParticipant>();\n    public DbSet<GamePhoto> GamePhotos => Set<GamePhoto>();")
p.write_text(text, encoding="utf-8")
print("dbcontext property added")