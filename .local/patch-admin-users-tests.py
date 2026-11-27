from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")

def patch(rel, pairs):
    p = root / rel
    raw = p.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        if old not in text:
            print("WARN", rel, "->", old[:70].replace("\n", " "))
            continue
        text = text.replace(old, new, 1)
        print("OK", rel)
    p.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))

# backend integration test
patch("tests/GroupGame.IntegrationTests/Auth/AdminUsersTests.cs", [(
    """    [Fact]
    public async Task List_AsRegularUser_ReturnsForbidden()""",
    """    [Fact]
    public async Task List_IncludesActiveSubscriptionPlanAndTerm()
    {
        var moderator = await IssueSessionAsync(TestDataSeeder.ModeratorEmail);
        using var client = CreateApiClient(moderator.AccessToken);

        using var response = await client.GetAsync("/api/admin/users?search=player1&page=1&pageSize=20");
        await AssertSuccessAsync(response, HttpStatusCode.OK);
        var page = await TestJson.ReadRootAsync(response);

        var player = page.Element("items").EnumerateArray()
            .Single(item => item.Text("email") == TestDataSeeder.PlayerEmail);
        Assert.Equal(TestDataSeeder.PremiumPlanCode, player.Text("planCode"));

        var subscription = player.GetProperty("subscription");
        Assert.Equal("Premium", subscription.Text("planName"));
        Assert.Equal("Active", subscription.Text("status"));
        Assert.False(string.IsNullOrWhiteSpace(subscription.Text("currentPeriodEnd")));
        Assert.False(string.IsNullOrWhiteSpace(subscription.Text("currentPeriodStart")));
    }

    [Fact]
    public async Task List_AsRegularUser_ReturnsForbidden()""",
)])

# frontend normalize fixture + assertions
patch("apps/admin-web/src/api/admin-normalize.test.ts", [(
    """        accountStatus: 'Active',
        roles: ['User'],
        emailConfirmed: true,
        createdAt: '2026-11-25T10:00:00+00:00',
      },
    ],
    page: 1,
    pageSize: 20,""",
    """        accountStatus: 'Active',
        roles: ['User'],
        emailConfirmed: true,
        createdAt: '2026-11-25T10:00:00+00:00',
        planCode: 'premium',
        subscription: {
          id: 'sub1',
          planCode: 'premium',
          planName: 'Premium',
          status: 'Active',
          currentPeriodStart: '2026-11-15T10:00:00+00:00',
          currentPeriodEnd: '2026-12-15T10:00:00+00:00',
          autoRenew: true,
          provider: 'Manual',
        },
      },
    ],
    page: 1,
    pageSize: 20,""",
), (
    """    expect(user.roles).toEqual(['User']);
    expect(user.preferredLanguage).toBe('ru');
  });""",
    """    expect(user.roles).toEqual(['User']);
    expect(user.preferredLanguage).toBe('ru');
    expect(user.subscription?.planName).toBe('Premium');
    expect(user.subscription?.status).toBe('Active');
    expect(user.subscription?.currentPeriodEnd).toBe('2026-12-15T10:00:00+00:00');
  });""",
)])
print("tests patched")
