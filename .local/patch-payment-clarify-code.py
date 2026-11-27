from pathlib import Path

root = Path(r"C:\Git\My\GroupGame")
changes = []


def patch(rel: str, pairs, label=None):
    path = root / rel
    raw = path.read_bytes()
    bom = raw[:3] == b"\xef\xbb\xbf"
    text = raw.decode("utf-8-sig" if bom else "utf-8").replace("\r\n", "\n")
    for old, new in pairs:
        old_n = old.replace("\r\n", "\n")
        new_n = new.replace("\r\n", "\n")
        if old_n not in text:
            print(f"WARN {label or rel}: NOT FOUND -> {old_n[:80]!r}")
            continue
        text = text.replace(old_n, new_n, 1)
        print(f"OK {label or rel}")
    path.write_bytes((("\ufeff" if bom else "") + text.replace("\n", "\r\n")).encode("utf-8"))


# ---------------------------------------------------------------- code
patch("src/GroupGame.Application/Features/Payments/PaymentGatewayResolver.cs", [(
    """/// Провайдер-заглушка для окружений без реального платёжного сервиса (Production по умолчанию):
/// симулятор оплаты в Production запрещён, поэтому checkout возвращает управляемую ошибку
/// «онлайн-оплата недоступна», а подписку активирует администратор вручную.""",
    """/// Провайдер-заглушка на период, пока внешний реальный платёжный сервис Production ещё не выбран:
/// симулятор оплаты в Production запрещён, поэтому checkout возвращает управляемую ошибку
/// «онлайн-оплата недоступна», а подписку активирует администратор вручную (временная схема, ADR-0004).""",
), (
    """            FailureReason: "Онлайн-оплата недоступна: платёжный сервис не подключён. " +
                           "Подписку может активировать администратор."));""",
    """            FailureReason: "Онлайн-оплата недоступна: внешний платёжный сервис ещё не подключён " +
                           "(провайдер не выбран). Подписку может активировать администратор."));""",
), (
    """                    "Симулятор оплаты (Payments:Provider=Simulated) запрещён в Production. " +
                    "Укажите реального провайдера или Payments:Provider=Disabled.");""",
    """                    "Симулятор оплаты (Payments:Provider=Simulated) запрещён в Production. " +
                    "Production использует внешнего реального провайдера; пока он не выбран — " +
                    "Payments:Provider=Disabled.");""",
), (
    """            $"{DisabledPaymentGateway.ProviderCode} (Production без оплаты). " +""",
    """            $"{DisabledPaymentGateway.ProviderCode} (Production: внешний провайдер ещё не выбран). " +""",
)])

patch("tests/GroupGame.UnitTests/Subscriptions/PaymentGatewayResolverTests.cs", [(
    """        Assert.Contains("Онлайн-оплата недоступна", session.FailureReason);""",
    """        Assert.Contains("Онлайн-оплата недоступна", session.FailureReason);
        Assert.Contains("внешний платёжный сервис ещё не подключён", session.FailureReason);""",
)])

# ---------------------------------------------------------------- scripts
patch("scripts/run-api.ps1", [(
    """#   Production  — БД GroupeGameBase, демо-данные не создаются, симулятор оплаты ЗАПРЕЩЁН
#                 (Payments:Provider=Disabled; подписку активирует администратор), миграции — только с -Migrate.""",
    """#   Production  — БД GroupeGameBase, демо-данные не создаются, оплата через внешний реальный
#                 провайдер (симулятор ЗАПРЕЩЁН); пока провайдер не выбран — Payments:Provider=Disabled:
#                 checkout 503, подписку активирует администратор; миграции только с -Migrate.""",
), (
    """$simulatorState = if ($paymentProvider -eq 'Simulated') { 'ВКЛЮЧЁН (демо)' } else { 'ЗАПРЕЩЁН' }
Write-Output "Режим:      $Mode"
Write-Output "База:       $dbName"
Write-Output "Оплата:     provider=$paymentProvider, симулятор $simulatorState\"""",
    """$paymentInfo = if ($paymentProvider -eq 'Simulated') {
    'Simulated (демо-оплата; только Development/Test)'
} elseif ($paymentProvider -eq 'Disabled') {
    'Disabled — внешний провайдер ещё не выбран: online-оплата недоступна, подписку активирует администратор'
} else {
    "$paymentProvider (внешний провайдер)"
}
Write-Output "Режим:      $Mode"
Write-Output "База:       $dbName"
Write-Output "Оплата:     $paymentInfo\"""",
)])

patch("scripts/_env.ps1", [(
    """#   Production       -> база GroupeGameBase (демо-данных нет, симулятор оплаты запрещён).""",
    """#   Production       -> база GroupeGameBase (демо-данных нет; оплата — внешний реальный провайдер,
#                       пока не выбран -> Payments:Provider=Disabled и ручная активация админом).""",
)])

patch("scripts/publish-production.ps1", [(
    """    throw "appsettings.Production.json: Payments:Provider=$provider, ожидается Disabled (симулятор оплаты в Production запрещён)."
""",
    """    throw "appsettings.Production.json: Payments:Provider=$provider; симулятор в Production запрещён. " +
          "Ожидается внешний реальный провайдер или временный Disabled (провайдер ещё не выбран)."
""",
), (
    """if ($config.Database.AutoMigrate -eq $true) {
    throw 'appsettings.Production.json: Database:AutoMigrate=true, для Production ожидается false (миграции вручную).'
}
""",
    """if ($config.Database.AutoMigrate -eq $true) {
    throw 'appsettings.Production.json: Database:AutoMigrate=true, для Production ожидается false (миграции вручную).'
}
""",
), (
    """Write-Step 'Production-конфигурация в порядке: Payments=Disabled, AutoMigrate=false, секреты не встроены.'""",
    """if ($provider -eq 'Disabled') {
    Write-Step 'Production-конфигурация: Payments=Disabled — внешний провайдер ещё не выбран (временно, ручная активация админом); AutoMigrate=false; секреты не встроены.'
}
else {
    Write-Step "Production-конфигурация: внешний провайдер Payments=$provider; AutoMigrate=false; секреты не встроены."
}""",
), (
    """Write-Output '  5. Проверьте: /health/ready=200, вход админа, каталог, checkout → 503 PAYMENT_UNAVAILABLE (симулятор в Production запрещён).'""",
    """Write-Output '  5. Проверьте: /health/ready=200, вход админа, каталог; пока внешний провайдер не подключён — checkout Premium → 503 PAYMENT_UNAVAILABLE и ручная активация админом (после подключения провайдера — оплата через него).'""",
)])

print("scripts/code done")
