using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace YouTubeFixer
{
    public static class RepairOrchestrator
    {
        public static List<RepairStep> CreateInitialSteps()
        {
            return new List<RepairStep>
            {
                new RepairStep(0, "Проверка интернета и диагностика системы"),
                new RepairStep(1, "Поиск и подготовка zapret"),
                new RepairStep(2, "Подбор лучшей стратегии zapret"),
                new RepairStep(3, "Расширенные режимы zapret (ipset / QUIC / DoH)"),
                new RepairStep(4, "Загрузка свежей версии zapret с GitHub"),
                new RepairStep(5, "Запасной обход ByeDPI"),
                new RepairStep(6, "Установка и контрольная проверка YouTube")
            };
        }

        public static async Task<RepairOutcome> RunFullRepairAsync(
            Action<RepairProgress> onProgress,
            CancellationToken ct)
        {
            AppStateStore.StartNewLogSession();
            RepairOutcome outcome = new RepairOutcome();

            Action<int, StepStatus, string, string, string, double, string> report =
                delegate(int idx, StepStatus status, string stepDetail, string headline, string subtext, double pct, string logLine)
                {
                    if (!string.IsNullOrEmpty(logLine)) AppStateStore.AppendLog(logLine);
                    if (onProgress != null)
                    {
                        RepairProgress p = new RepairProgress();
                        p.HasStepUpdate = idx >= 0;
                        p.StepIndex = idx;
                        p.StepStatus = status;
                        p.StepDetail = stepDetail ?? string.Empty;
                        p.Headline = headline ?? string.Empty;
                        p.Subtext = subtext ?? string.Empty;
                        p.Percent = pct;
                        p.LogMessage = logLine ?? string.Empty;
                        onProgress(p);
                    }
                };

            Action<string> logOnly = delegate(string msg)
            {
                AppStateStore.AppendLog(msg);
                if (onProgress != null)
                {
                    RepairProgress p = new RepairProgress();
                    p.HasStepUpdate = false;
                    p.Percent = -1;
                    p.LogMessage = msg;
                    onProgress(p);
                }
            };

            bool wasCancelled = false;
            try
            {
                // STEP 1: Diagnostics & auto-fixes
                report(0, StepStatus.Running, "Проверяю сеть и службы...",
                    "Проверяю интернет и систему...",
                    "Ищу возможные конфликты. Не закрывайте окно, это займёт несколько секунд.",
                    5, "=== Этап 1: Диагностика системы ===");

                NetworkIdentity currentNet = await NetworkProfileStore.DetectCurrentNetworkAsync(ct).ConfigureAwait(false);
                outcome.NetworkDisplayName = currentNet.DisplayName;
                logOnly("Текущая сеть: " + currentNet.DisplayName + " (ID: " + currentNet.Id + ")");

                NetworkProfileRecord savedNetProfile = NetworkProfileStore.FindByNetworkId(currentNet.Id);
                if (savedNetProfile != null)
                {
                    logOnly(string.Format("Найдена сохранённая рабочая настройка для этой сети: {0} / {1} {2}",
                        savedNetProfile.Method,
                        savedNetProfile.ZapretStrategy,
                        savedNetProfile.ByeDpiPreset));
                }

                // Temporarily stop our own proxies so direct internet & zapret tests are accurate
                await FallbackManager.StopByeDpiAsync(ct).ConfigureAwait(false);
                await SingBoxManager.DisconnectAsync(ct).ConfigureAwait(false);

                DiagnosticsReport diag = await SystemDiagnostics.RunDiagnosticsAsync(true, logOnly, ct).ConfigureAwait(false);
                foreach (DiagnosticIssue issue in diag.Issues)
                {
                    logOnly(string.Format("[{0}] {1}{2}", issue.Severity, issue.Title,
                        string.IsNullOrEmpty(issue.Detail) ? "" : (" — " + issue.Detail)));
                }

                if (!diag.GeneralInternetOk)
                {
                    report(0, StepStatus.Failed, "Нет интернета",
                        "На компьютере нет интернета",
                        "Проверьте кабель, Wi-Fi или перезагрузите роутер.",
                        100, "Остановка: нет подключения к интернету.");
                    outcome.NoInternet = true;
                    outcome.Summary = "Интернет не работает. Проверьте кабель, Wi-Fi или роутер, затем нажмите «Починить YouTube» снова.";
                    return outcome;
                }

                int fixedCount = diag.Issues.Count(delegate(DiagnosticIssue i) { return i.AutoFixed; });
                report(0, StepStatus.Success, fixedCount > 0 ? ("Исправлено: " + fixedCount) : "Сеть в порядке",
                    "Система проверена", "Перехожу к поиску zapret...", 12, "Диагностика завершена.");

                // STEP 2: Discover zapret installations & unpack archives
                report(1, StepStatus.Running, "Ищу папки и архивы zapret...",
                    "Ищу zapret на компьютере...",
                    "Проверяю папки и архивы zapret любой версии.",
                    15, "=== Этап 2: Поиск zapret ===");

                List<ZapretInstallation> installs = ZapretDiscovery.DiscoverAll(true, logOnly);
                if (installs.Count == 0)
                {
                    report(1, StepStatus.Warning, "Локально не найден",
                        "Локальный zapret не найден", "Скачаю свежую версию с GitHub...", 20,
                        "Локальных версий zapret не найдено.");
                }
                else
                {
                    foreach (ZapretInstallation inst in installs)
                    {
                        ZapretEngine.EnsureUserLists(inst.RootPath);
                        ZapretEngine.EnsureYouTubeDomainsInLists(inst.RootPath);
                        logOnly(string.Format("Найден zapret v{0}: {1} ({2} стратегий) [{3}]",
                            inst.Version, inst.RootPath, inst.StrategyFiles.Count, inst.Source));
                    }
                    report(1, StepStatus.Success,
                        string.Format("Найдено версий: {0} (свежая: v{1})", installs.Count, installs[0].Version),
                        "zapret найден и готов к проверке", "Останавливаю старую службу и начинаю подбор...", 22,
                        "Поиск zapret завершён.");
                }

                // Stop any running zapret before testing
                await ZapretEngine.StopAllZapretAsync(ct).ConfigureAwait(false);

                StrategyTestResult winningResult = null;
                ZapretInstallation winningInstall = null;
                bool matchedRememberedProfile = false;

                // STEP 3: Fast-path remembered strategy for this exact network, then full scan
                if (savedNetProfile != null
                    && savedNetProfile.Method == FallbackMethod.ZapretService.ToString()
                    && !string.IsNullOrEmpty(savedNetProfile.ZapretRoot)
                    && !string.IsNullOrEmpty(savedNetProfile.ZapretStrategy)
                    && ZapretDiscovery.IsZapretRoot(savedNetProfile.ZapretRoot))
                {
                    string batCandidate = System.IO.Path.Combine(savedNetProfile.ZapretRoot, savedNetProfile.ZapretStrategy + ".bat");
                    if (System.IO.File.Exists(batCandidate))
                    {
                        report(2, StepStatus.Running, "Проверяю прошлую настройку...",
                            "Проверяю знакомую настройку для этой сети...",
                            string.Format("В прошлый раз в «{0}» сработала «{1}».", currentNet.DisplayName, savedNetProfile.ZapretStrategy),
                            24,
                            string.Format("Быстрый тест сохранённой стратегии для сети «{0}»: {1}", currentNet.DisplayName, savedNetProfile.ZapretStrategy));

                        ZapretEngine.EnsureUserLists(savedNetProfile.ZapretRoot);
                        ZapretEngine.EnsureYouTubeDomainsInLists(savedNetProfile.ZapretRoot);
                        if (!string.IsNullOrEmpty(savedNetProfile.ZapretIpsetMode))
                        {
                            ZapretEngine.SetIpsetMode(savedNetProfile.ZapretRoot, savedNetProfile.ZapretIpsetMode);
                        }

                        ZapretStrategy rememberedStrat = ZapretEngine.ParseStrategyBat(batCandidate, savedNetProfile.ZapretRoot);
                        if (rememberedStrat.ParseOk && await ZapretEngine.StartStrategyDirectAsync(rememberedStrat, ct).ConfigureAwait(false))
                        {
                            YouTubeCheckResult remCheck = await YouTubeTester.TestVideoStreamDeepAsync(null, ct).ConfigureAwait(false);
                            if (remCheck.IsHealthy)
                            {
                                logOnly("Быстрый тест успешен! " + remCheck.Summary);
                                winningResult = new StrategyTestResult();
                                winningResult.Strategy = rememberedStrat;
                                winningResult.IpsetMode = savedNetProfile.ZapretIpsetMode;
                                winningResult.StartedOk = true;
                                winningResult.DeepCheck = remCheck;
                                winningResult.Score = 250;

                                winningInstall = new ZapretInstallation();
                                winningInstall.RootPath = savedNetProfile.ZapretRoot;
                                winningInstall.WinwsPath = rememberedStrat.WinwsPath;
                                winningInstall.Version = ZapretDiscovery.DetectVersion(savedNetProfile.ZapretRoot);
                                winningInstall.IsZapretV2 = rememberedStrat.WinwsPath.EndsWith("winws2.exe", StringComparison.OrdinalIgnoreCase);
                                matchedRememberedProfile = true;

                                report(2, StepStatus.Success, "Вспомнил: " + rememberedStrat.Name,
                                    "Прошлая настройка снова работает!", "Закрепляю службу и перепроверяю YouTube...", 88,
                                    "Мгновенный успех по памяти сети: " + rememberedStrat.Name);
                                report(3, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                                report(4, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                                report(5, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                            }
                            else
                            {
                                logOnly("Прошлая стратегия сейчас не тянет — запускаю полный подбор.");
                                await ZapretEngine.StopAllZapretAsync(ct).ConfigureAwait(false);
                            }
                        }
                    }
                }

                if (!matchedRememberedProfile && installs.Count > 0)
                {
                    report(2, StepStatus.Running, "Тестирую стратегии...",
                        "Подбираю лучшую настройку zapret...",
                        "Это может занять 1–3 минуты. Не закрывайте окно, программа работает.",
                        25, "=== Этап 3: Подбор стратегии zapret ===");

                    int maxInstalls = Math.Min(installs.Count, 2);
                    for (int idx = 0; idx < maxInstalls; idx++)
                    {
                        ct.ThrowIfCancellationRequested();
                        ZapretInstallation inst = installs[idx];
                        string ipsetMode = ZapretEngine.GetIpsetMode(inst.RootPath);
                        StrategyTestResult best = await TestInstallationAsync(
                            inst, ipsetMode, true, 2, 25, 58, report, logOnly, ct).ConfigureAwait(false);

                        if (best != null && best.DeepCheck != null && best.DeepCheck.IsHealthy)
                        {
                            winningResult = best;
                            winningInstall = inst;
                            break;
                        }
                        if (winningResult == null || (best != null && best.Score > winningResult.Score))
                        {
                            winningResult = best;
                            winningInstall = inst;
                        }
                    }

                    if (winningResult != null && winningResult.DeepCheck != null && winningResult.DeepCheck.IsHealthy)
                    {
                        report(2, StepStatus.Success, "Найдена: " + winningResult.Strategy.Name,
                            "Найдена рабочая стратегия!", "Устанавливаю и выполняю финальную проверку...", 88,
                            "Успех на этапе 3: " + winningResult.Strategy.Name);
                        report(3, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                        report(4, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                        report(5, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                    }
                    else
                    {
                        report(2, StepStatus.Warning, "Идеальной стратегии не найдено",
                            "Стандартный подбор не дал идеального видео",
                            "Пробую расширенные режимы zapret...", 60,
                            "Этап 3 не дал полностью рабочего видеопотока.");
                    }
                }
                else if (!matchedRememberedProfile)
                {
                    report(2, StepStatus.Skipped, "Нет локального zapret", "", "", 60, "");
                }

                // STEP 4: Advanced zapret modes (ipset=any, ipset=loaded update, QUIC off, DoH if DNS issue)
                if ((winningResult == null || winningResult.DeepCheck == null || !winningResult.DeepCheck.IsHealthy) && installs.Count > 0)
                {
                    report(3, StepStatus.Running, "Меняю ipset / QUIC / DNS...",
                        "Пробую расширенные настройки...",
                        "Переключаю режимы фильтрации и отключаю мешающий протокол QUIC.",
                        62, "=== Этап 4: Расширенные режимы zapret ===");

                    ZapretInstallation primary = installs[0];
                    string origIpset = ZapretEngine.GetIpsetMode(primary.RootPath);

                    // Disable browser QUIC (helps video buffering/freezes)
                    FallbackManager.DisableBrowserQuic(logOnly);

                    // Enable DoH if diagnostics detected DNS hijack OR last check had SSL/DNS error
                    bool needDoh = diag.DnsLooksHijacked
                        || (winningResult != null && winningResult.FastCheck != null && winningResult.FastCheck.DnsOrSslIssue);
                    if (needDoh)
                    {
                        await FallbackManager.EnableWindows11DoHAsync(logOnly, ct).ConfigureAwait(false);
                    }

                    // Try ipset = any (if it wasn't already)
                    if (origIpset != "any")
                    {
                        logOnly("Переключаю ipset в режим 'any' и повторяю подбор...");
                        ZapretEngine.SetIpsetMode(primary.RootPath, "any");
                        StrategyTestResult anyBest = await TestInstallationAsync(
                            primary, "any", false, 3, 63, 71, report, logOnly, ct).ConfigureAwait(false);

                        if (anyBest != null && anyBest.DeepCheck != null && anyBest.DeepCheck.IsHealthy)
                        {
                            winningResult = anyBest;
                            winningInstall = primary;
                        }
                    }

                    // If still not healthy, try updating ipset from GitHub and testing loaded mode
                    if (winningResult == null || winningResult.DeepCheck == null || !winningResult.DeepCheck.IsHealthy)
                    {
                        logOnly("Обновляю список ipset с GitHub и пробую режим 'loaded'...");
                        bool updated = await ZapretEngine.UpdateIpsetFromGitHubAsync(primary.RootPath, ct).ConfigureAwait(false);
                        if (updated)
                        {
                            ZapretEngine.SetIpsetMode(primary.RootPath, "loaded");
                            StrategyTestResult loadedBest = await TestInstallationAsync(
                                primary, "loaded", false, 3, 71, 76, report, logOnly, ct).ConfigureAwait(false);

                            if (loadedBest != null && loadedBest.DeepCheck != null && loadedBest.DeepCheck.IsHealthy)
                            {
                                winningResult = loadedBest;
                                winningInstall = primary;
                            }
                        }
                        else
                        {
                            ZapretEngine.SetIpsetMode(primary.RootPath, origIpset);
                        }
                    }

                    // If still not healthy and we haven't tried DoH yet, try enabling DoH once and re-checking top strategies
                    if ((winningResult == null || winningResult.DeepCheck == null || !winningResult.DeepCheck.IsHealthy) && !needDoh)
                    {
                        logOnly("Пробую включить защищённый DNS (DoH) и перепроверить лучшие стратегии...");
                        bool dohOk = await FallbackManager.EnableWindows11DoHAsync(logOnly, ct).ConfigureAwait(false);
                        if (dohOk)
                        {
                            StrategyTestResult dohBest = await TestInstallationAsync(
                                primary, ZapretEngine.GetIpsetMode(primary.RootPath), false, 3, 76, 80, report, logOnly, ct).ConfigureAwait(false);
                            if (dohBest != null && dohBest.DeepCheck != null && dohBest.DeepCheck.IsHealthy)
                            {
                                winningResult = dohBest;
                                winningInstall = primary;
                            }
                        }
                    }

                    if (winningResult != null && winningResult.DeepCheck != null && winningResult.DeepCheck.IsHealthy)
                    {
                        report(3, StepStatus.Success, "Сработало: " + winningResult.Strategy.Name + " (" + winningResult.IpsetMode + ")",
                            "Найдена рабочая комбинация!", "Устанавливаю и проверяю...", 88,
                            "Успех на этапе 4.");
                        report(4, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                        report(5, StepStatus.Skipped, "Не потребовалось", "", "", 88, "");
                    }
                    else
                    {
                        report(3, StepStatus.Warning, "Не помогло",
                            "Расширенные режимы не помогли",
                            "Пробую скачать свежий zapret с GitHub...", 81,
                            "Этап 4 не дал рабочего видеопотока.");
                    }
                }

                // STEP 5: Download latest zapret release from GitHub
                if (winningResult == null || winningResult.DeepCheck == null || !winningResult.DeepCheck.IsHealthy)
                {
                    report(4, StepStatus.Running, "Скачиваю с GitHub...",
                        "Скачиваю свежую версию zapret...",
                        "Иногда провайдер меняет блокировки и помогает более новый релиз.",
                        82, "=== Этап 5: Свежая версия zapret с GitHub ===");

                    try
                    {
                        ZapretInstallation latest = await GitHubDownloader.DownloadLatestZapretAsync(logOnly, ct).ConfigureAwait(false);
                        bool alreadyTested = installs.Any(delegate(ZapretInstallation x)
                        {
                            return x.RootPath.Equals(latest.RootPath, StringComparison.OrdinalIgnoreCase);
                        });

                        if (alreadyTested && installs.Count > 0)
                        {
                            report(4, StepStatus.Skipped, "Уже стоит последняя (v" + latest.Version + ")",
                                "На компьютере уже последняя версия zapret",
                                "Перехожу к запасному способу...", 86,
                                "Последняя версия с GitHub уже установлена: v" + latest.Version);
                        }
                        else
                        {
                            ZapretEngine.EnsureUserLists(latest.RootPath);
                            ZapretEngine.EnsureYouTubeDomainsInLists(latest.RootPath);
                            string ipMode = ZapretEngine.GetIpsetMode(latest.RootPath);
                            StrategyTestResult latestBest = await TestInstallationAsync(
                                latest, ipMode, true, 4, 83, 88, report, logOnly, ct).ConfigureAwait(false);

                            if (latestBest != null && latestBest.DeepCheck != null && latestBest.DeepCheck.IsHealthy)
                            {
                                winningResult = latestBest;
                                winningInstall = latest;
                                report(4, StepStatus.Success, "v" + latest.Version + ": " + latestBest.Strategy.Name,
                                    "Свежий zapret сработал!", "Устанавливаю службу...", 90,
                                    "Успех на этапе 5 (GitHub v" + latest.Version + ").");
                                report(5, StepStatus.Skipped, "Не потребовалось", "", "", 90, "");
                            }
                            else
                            {
                                report(4, StepStatus.Warning, "v" + latest.Version + " не пробил сеть",
                                    "Новый zapret тоже не справился",
                                    "Пробую альтернативный обход ByeDPI...", 88,
                                    "Свежий zapret не дал рабочего YouTube.");
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        report(4, StepStatus.Warning, "Не удалось скачать",
                            "Не удалось скачать обновление zapret",
                            "Перехожу к запасному обходу ByeDPI...", 88,
                            "Ошибка загрузки zapret с GitHub: " + ex.Message);
                    }
                }

                // STEP 6: ByeDPI fallback (only if zapret completely failed)
                if (winningResult == null || winningResult.DeepCheck == null || !winningResult.DeepCheck.IsHealthy)
                {
                    await ZapretEngine.StopAllZapretAsync(ct).ConfigureAwait(false);
                    report(5, StepStatus.Running, "Проверяю ByeDPI...",
                        "Пробую альтернативный обход (ByeDPI)...",
                        "Русские сайты, банки и Госуслуги пойдут напрямую без замедления.",
                        89, "=== Этап 6: Запасной обход ByeDPI ===");

                    ByeDpiOutcome bd = await FallbackManager.TryByeDpiFallbackAsync(logOnly, ct).ConfigureAwait(false);
                    if (bd.Success)
                    {
                        report(5, StepStatus.Success, "Работает (" + bd.PresetName + ")",
                            "ByeDPI смог открыть YouTube!", "Выполняю контрольную проверку...", 94,
                            "Успех ByeDPI: " + bd.PresetName);

                        report(6, StepStatus.Running, "Проверяю YouTube...",
                            "Финальная проверка YouTube...", "Открываю сайт и проверяю загрузку видео...", 96,
                            "=== Этап 7: Контрольная проверка ===");

                        YouTubeCheckResult finalCheck = await YouTubeTester.CheckCurrentYouTubeAsync(ct).ConfigureAwait(false);
                        outcome.FinalCheck = finalCheck;
                        outcome.Method = FallbackMethod.ByeDpiProxy;
                        outcome.ActiveDescription = "ByeDPI (" + bd.PresetName + ")";

                        if (finalCheck.IsHealthy)
                        {
                            outcome.Success = true;
                            outcome.Summary = "YouTube работает через запасной обход ByeDPI. Российские сайты и банки открываются напрямую.";
                            NetworkProfileRecord bdRec = new NetworkProfileRecord();
                            bdRec.NetworkId = currentNet.Id;
                            bdRec.DisplayName = currentNet.DisplayName;
                            bdRec.Method = FallbackMethod.ByeDpiProxy.ToString();
                            bdRec.ByeDpiPreset = bd.PresetName;
                            NetworkProfileStore.SaveProfile(bdRec);
                            report(6, StepStatus.Success, "YouTube работает!",
                                "Готово! YouTube работает", outcome.Summary, 100, "Контрольная проверка пройдена (ByeDPI).");
                            return outcome;
                        }
                        else if (finalCheck.SiteOk)
                        {
                            outcome.Success = true;
                            outcome.SuggestVpnKey = true;
                            outcome.Summary = "Сайт YouTube открывается через ByeDPI, но видео грузится медленно. При необходимости попробуйте VPN-ключ или подписку ниже.";
                            report(6, StepStatus.Warning, "Видео медленно",
                                "YouTube открывается с ограничениями", outcome.Summary, 100, "Контрольная проверка (ByeDPI): " + finalCheck.Status);
                            return outcome;
                        }
                    }
                    else
                    {
                        report(5, StepStatus.Warning, "Не сработал",
                            "ByeDPI не смог пробить сеть",
                            "Провайдер использует жёсткую блокировку.", 95,
                            "ByeDPI не сработал: " + bd.ErrorMessage);
                    }
                }

                // STEP 7: Install winning zapret strategy as service & verify
                if (winningResult != null && winningResult.Strategy != null && winningInstall != null)
                {
                    // Even if deep check wasn't 100% healthy, only install if site at least works
                    bool siteWorked = (winningResult.DeepCheck != null && winningResult.DeepCheck.SiteOk)
                                   || (winningResult.FastCheck != null && winningResult.FastCheck.SiteOk);

                    if (siteWorked)
                    {
                        report(6, StepStatus.Running, "Ставлю службу zapret...",
                            "Устанавливаю лучшую настройку...",
                            "Закрепляю zapret в автозапуске Windows и перепроверяю YouTube.",
                            94, "=== Этап 7: Установка службы и проверка ===");

                        if (!string.IsNullOrEmpty(winningResult.IpsetMode))
                        {
                            ZapretEngine.SetIpsetMode(winningInstall.RootPath, winningResult.IpsetMode);
                        }

                        bool installed = await ZapretEngine.InstallStrategyServiceAsync(winningResult.Strategy, logOnly, ct).ConfigureAwait(false);
                        if (installed)
                        {
                            AppAppliedState st = AppStateStore.Load();
                            st.ActiveMethod = FallbackMethod.ZapretService.ToString();
                            st.ZapretRoot = winningInstall.RootPath;
                            st.ZapretStrategy = winningResult.Strategy.Name;
                            st.ZapretIpsetMode = winningResult.IpsetMode;
                            AppStateStore.Save(st);

                            await Task.Delay(700, ct).ConfigureAwait(false);
                            YouTubeCheckResult finalCheck = await YouTubeTester.CheckCurrentYouTubeAsync(ct).ConfigureAwait(false);
                            outcome.FinalCheck = finalCheck;
                            outcome.Method = FallbackMethod.ZapretService;
                            outcome.AppliedZapretPath = winningInstall.RootPath;
                            outcome.AppliedStrategyName = winningResult.Strategy.Name;
                            outcome.ActiveDescription = string.Format("zapret v{0}: {1}", winningInstall.Version, winningResult.Strategy.Name);

                            if (finalCheck.IsHealthy)
                            {
                                outcome.Success = true;
                                outcome.Summary = matchedRememberedProfile
                                    ? string.Format("Вспомнил рабочую настройку для сети «{0}» — стратегия «{1}» снова работает!", currentNet.DisplayName, winningResult.Strategy.Name)
                                    : string.Format("YouTube и видео работают отлично! Установлена стратегия «{0}» (автозапуск включён).", winningResult.Strategy.Name);

                                NetworkProfileRecord zRec = new NetworkProfileRecord();
                                zRec.NetworkId = currentNet.Id;
                                zRec.DisplayName = currentNet.DisplayName;
                                zRec.Method = FallbackMethod.ZapretService.ToString();
                                zRec.ZapretRoot = winningInstall.RootPath;
                                zRec.ZapretVersion = winningInstall.Version;
                                zRec.ZapretStrategy = winningResult.Strategy.Name;
                                zRec.ZapretIpsetMode = winningResult.IpsetMode;
                                NetworkProfileStore.SaveProfile(zRec);

                                report(6, StepStatus.Success, "YouTube работает!",
                                    "Готово! YouTube работает", outcome.Summary, 100, "Контрольная проверка пройдена.");
                                return outcome;
                            }
                            else if (finalCheck.SiteOk)
                            {
                                outcome.Success = true;
                                outcome.SuggestVpnKey = true;
                                outcome.Summary = "Сайт YouTube открывается, но видео может грузиться медленно. Если ролик зависает — попробуйте вставить VPN-ключ ниже.";
                                report(6, StepStatus.Warning, "Частично работает",
                                    "YouTube открывается с ограничениями", outcome.Summary, 100, "Контрольная проверка: SlowVideo.");
                                return outcome;
                            }
                        }
                    }
                }

                // Total failure — clean guidance to VPN key box
                await ZapretEngine.StopAllZapretAsync(ct).ConfigureAwait(false);
                report(6, StepStatus.Failed, "Нужен VPN-ключ",
                    "Не удалось починить автоматически",
                    "Похоже, ваш провайдер жёстко блокирует YouTube. Попробуйте вставить VPN-ключ ниже.",
                    100, "Автоматический подбор не дал рабочего результата. Рекомендован VPN-ключ.");

                outcome.Success = false;
                outcome.SuggestVpnKey = true;
                outcome.Summary = "Автоматические способы (zapret и ByeDPI) не смогли обойти блокировку в этой сети. Вставьте VPN-ключ ниже (в режиме «Только для YouTube») или сохраните отчёт для мастера.";
                return outcome;
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
            }
            catch (Exception ex)
            {
                logOnly("КРИТИЧЕСКАЯ ОШИБКА: " + ex.ToString());
                outcome.Success = false;
                outcome.SuggestVpnKey = true;
                outcome.Summary = "Произошла ошибка во время настройки: " + ex.Message;
                report(-1, StepStatus.Failed, "", "Ошибка при настройке", outcome.Summary, 100, "");
                return outcome;
            }

            if (wasCancelled)
            {
                await ZapretEngine.StopAllZapretAsync(CancellationToken.None).ConfigureAwait(false);
                outcome.Cancelled = true;
                outcome.Summary = "Операция остановлена пользователем.";
                report(-1, StepStatus.Warning, "", "Остановлено", "Вы можете запустить проверку снова в любой момент.", 0, "Остановлено пользователем.");
                return outcome;
            }

            return outcome;
        }

        private static async Task<StrategyTestResult> TestInstallationAsync(
            ZapretInstallation inst,
            string ipsetMode,
            bool testAllStrategies,
            int stepIndex,
            double startPct,
            double endPct,
            Action<int, StepStatus, string, string, string, double, string> report,
            Action<string> log,
            CancellationToken ct)
        {
            List<ZapretStrategy> all = ZapretEngine.LoadStrategies(inst)
                .Where(delegate(ZapretStrategy s) { return s.ParseOk; })
                .ToList();

            if (all.Count == 0)
            {
                log("В " + inst.RootPath + " не найдено корректных стратегий.");
                return null;
            }

            // Order recommended strategies first, keeping natural order
            List<ZapretStrategy> ordered = all
                .OrderBy(delegate(ZapretStrategy s) { return s.NotRecommended ? 1 : 0; })
                .ToList();

            // When re-testing in advanced mode, test a diverse subset of up to 10 strategies first to keep time reasonable
            List<ZapretStrategy> toTest = ordered;
            if (!testAllStrategies && ordered.Count > 10)
            {
                toTest = ordered.Take(10).ToList();
            }

            List<StrategyTestResult> fastResults = new List<StrategyTestResult>();
            for (int i = 0; i < toTest.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                ZapretStrategy strat = toTest[i];
                double pct = startPct + ((endPct - startPct) * (i / (double)Math.Max(1, toTest.Count)));
                string stepText = string.Format("Стратегия {0} из {1}: {2}", i + 1, toTest.Count, strat.Name);

                report(stepIndex, StepStatus.Running, stepText,
                    string.Format("Проверяю zapret v{0} ({1} из {2})", inst.Version, i + 1, toTest.Count),
                    string.Format("Тестирую «{0}» (ipset: {1}). Не закрывайте окно, осталось примерно {2} сек.",
                        strat.Name, ipsetMode, Math.Max(5, (toTest.Count - i) * 4)),
                    pct,
                    string.Format("[v{0} | ipset={1}] ({2}/{3}) Тест {4}...", inst.Version, ipsetMode, i + 1, toTest.Count, strat.Name));

                bool started = await ZapretEngine.StartStrategyDirectAsync(strat, ct).ConfigureAwait(false);
                StrategyTestResult r = new StrategyTestResult();
                r.Strategy = strat;
                r.IpsetMode = ipsetMode;
                r.StartedOk = started;

                if (!started)
                {
                    r.Score = -1000;
                    r.Note = "Не запустилась (winws.exe закрылся)";
                    log("  -> не запустилась.");
                    fastResults.Add(r);
                    continue;
                }

                YouTubeCheckResult fast = await YouTubeTester.TestFastAsync(null, ct).ConfigureAwait(false);
                r.FastCheck = fast;
                r.Score = ZapretEngine.ScoreFastCheck(fast, strat);
                r.Note = fast.Summary;
                log(string.Format("  -> балл={0}, сайт={1}, карт={2}, redir={3}, freeze={4}",
                    r.Score, fast.SiteOk ? "OK" : "NO", fast.ImageOk ? "OK" : "NO",
                    fast.RedirectorOk ? "OK" : "NO", fast.Freeze16to20Kb ? "YES" : "NO"));
                fastResults.Add(r);

                // If we got an instant strong candidate, still test top 3 unless we're on a fast re-run and hit a perfect score
                if (!testAllStrategies && fast.SiteOk && fast.ImageOk && fast.RedirectorOk && !fast.Freeze16to20Kb && r.Score >= 130)
                {
                    break;
                }
            }

            // Deep video-stream test on the top 3 candidates
            List<StrategyTestResult> topCandidates = fastResults
                .Where(delegate(StrategyTestResult r) { return r.StartedOk && r.FastCheck != null && r.FastCheck.SiteOk; })
                .OrderByDescending(delegate(StrategyTestResult r) { return r.Score; })
                .Take(3)
                .ToList();

            StrategyTestResult bestDeep = null;
            for (int i = 0; i < topCandidates.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                StrategyTestResult cand = topCandidates[i];
                log(string.Format("Глубокая проверка видеопотока ({0}/{1}): {2}...", i + 1, topCandidates.Count, cand.Strategy.Name));
                report(stepIndex, StepStatus.Running,
                    "Проверка видео: " + cand.Strategy.Name,
                    "Проверяю реальную загрузку видео...",
                    string.Format("Кандидат {0} из {1}: «{2}». Загружаю фрагмент ролика.", i + 1, topCandidates.Count, cand.Strategy.Name),
                    endPct - 1,
                    "");

                bool started = await ZapretEngine.StartStrategyDirectAsync(cand.Strategy, ct).ConfigureAwait(false);
                if (!started) continue;

                YouTubeCheckResult deep = await YouTubeTester.TestVideoStreamDeepAsync(null, ct).ConfigureAwait(false);
                cand.DeepCheck = deep;
                if (deep.IsHealthy)
                {
                    cand.Score += 100 + (int)Math.Min(50, deep.VideoSpeedKBps / 20.0);
                    log(string.Format("  -> ВИДЕО OK! {0}", deep.Summary));
                    if (bestDeep == null || cand.Score > bestDeep.Score)
                    {
                        bestDeep = cand;
                    }
                    // Immediately return first healthy high-speed candidate if it's clearly fast
                    if (deep.VideoSpeedKBps >= 200 || !deep.VideoStreamTested)
                    {
                        await ZapretEngine.StopAllZapretAsync(ct).ConfigureAwait(false);
                        return bestDeep;
                    }
                }
                else
                {
                    log(string.Format("  -> видео слабое/зависает: {0}", deep.Summary));
                    if (bestDeep == null || cand.Score > bestDeep.Score)
                    {
                        bestDeep = cand;
                    }
                }
            }

            await ZapretEngine.StopAllZapretAsync(ct).ConfigureAwait(false);
            if (bestDeep != null) return bestDeep;
            return fastResults.OrderByDescending(delegate(StrategyTestResult r) { return r.Score; }).FirstOrDefault();
        }
    }
}
