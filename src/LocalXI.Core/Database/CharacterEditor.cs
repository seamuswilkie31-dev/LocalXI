using LocalXI.Core.Game;
using LocalXI.Core.Server;
using MySqlConnector;

namespace LocalXI.Core.Database;

public sealed record CharacterSummary(uint Id, string Name, string Account, int MainJob, int MainLevel)
{
    public string Label => MainLevel > 0 ? $"{Name}  ({Jobs.Abbreviation(MainJob)} {MainLevel}, {Account})" : $"{Name}  ({Account})";
}

public sealed record InventoryItem(int Slot, int ItemId, string Name, uint Quantity, bool Equipped);

public sealed record ItemInfo(int ItemId, string Name, int StackSize, bool Rare, bool Ex, bool GmOnly);

public sealed record JobLevel(int JobId, string Column, int Level, bool Unlocked)
{
    public string Abbreviation => Jobs.Abbreviation(JobId);
}

public sealed record FameRegion(string Column, string Name, bool Classic);

/// <summary>GM level 0-5, GM mode (icon and name colour) at login, and the New Adventurer "?" icon.</summary>
/// <summary>A character's GM level and the icons by their name: GM mode, the New Adventurer "?" and the mentor flag.</summary>
public sealed record GmSettings(int Level, bool GmMode, bool NewAdventurer, bool Mentor = false);

/// <summary>Slots in each storage container (char_storage); Mog Safe 2 shares the Mog Safe's size.</summary>
public sealed record StorageSizes(int Inventory, int Safe, int Locker, bool LockerLeased, int Satchel, int Sack, int Case, int Wardrobes);

/// <summary>
/// Sub job unlocked, Dual Wield on every job (LocalXI module), every unlockable weapon skill learned, every map key
/// item owned, and every mount key item owned (with the chocobo license).
/// </summary>
public sealed record AbilityUnlocks(bool SubJob, bool DualWield, bool AllWeaponSkills, bool AllMaps, bool AllMounts = false);

/// <summary>Key item lists the ability switches need, read from the installed server (see GameCatalog).</summary>
public sealed record KeyItemSets(IReadOnlyCollection<int> Maps, IReadOnlyCollection<int> Mounts);

/// <summary>One crafting skill (fishing or a synthesis craft) as a whole level, with its guild rank (xi.craftRank).</summary>
public sealed record CraftSkill(int SkillId, string Name, int Level, int Rank);

/// <summary>A spell_list group (xi.magic.spellGroup) with how many of its player spells a character knows.</summary>
public sealed record SpellGroupCount(int Group, string Name, int Total, int Learned);

/// <summary>
/// Edits a character's saved data the way LandSandBoat itself stores it. The game server keeps logged-in characters
/// in memory and writes them back on logout, so edits are only safe while the character is offline; callers stop
/// the server first.
/// </summary>
public sealed class CharacterEditor(GameDatabase database)
{
    public const int GilItemId = 65535;
    private const int InventoryLocation = 0;
    private const int LinkshellType = 2;
    private const int CurrencyType = 8;
    private const long FlagGmOnly = 0x0002;
    private const long FlagEx = 0x4000;
    private const long FlagRare = 0x8000;
    private const long FlagNoRareCheck = 0x20000;
    public const uint MaxGil = 999_999_999;

    /// <summary>char_jobs columns by job id (xi.job), excluding Monstrosity.</summary>
    public static readonly IReadOnlyList<(int Id, string Column)> JobColumns =
    [
        (1, "war"), (2, "mnk"), (3, "whm"), (4, "blm"), (5, "rdm"), (6, "thf"), (7, "pld"), (8, "drk"), (9, "bst"), (10, "brd"),
        (11, "rng"), (12, "sam"), (13, "nin"), (14, "drg"), (15, "smn"), (16, "blu"), (17, "cor"), (18, "pup"), (19, "dnc"),
        (20, "sch"), (21, "geo"), (22, "run"),
    ];

    public static readonly IReadOnlyList<FameRegion> FameRegions =
    [
        new("fame_sandoria", "San d'Oria", true),
        new("fame_bastok", "Bastok", true),
        new("fame_windurst", "Windurst", true),
        new("fame_norg", "Norg", true),
        new("fame_aby_konschtat", "Abyssea - Konschtat", false),
        new("fame_aby_tahrongi", "Abyssea - Tahrongi", false),
        new("fame_aby_latheine", "Abyssea - La Theine", false),
        new("fame_aby_misareaux", "Abyssea - Misareaux", false),
        new("fame_aby_vunkerl", "Abyssea - Vunkerl", false),
        new("fame_aby_attohwa", "Abyssea - Attohwa", false),
        new("fame_aby_altepa", "Abyssea - Altepa", false),
        new("fame_aby_grauberg", "Abyssea - Grauberg", false),
        new("fame_aby_uleguerand", "Abyssea - Uleguerand", false),
        new("fame_adoulin", "Adoulin", false),
    ];

    public Task<IReadOnlyList<CharacterSummary>> ListCharactersAsync(CancellationToken cancellationToken = default) =>
        database.QueryAsync(
            "SELECT c.charid, c.charname, COALESCE(a.login, ''), COALESCE(s.mjob, 0), COALESCE(s.mlvl, 0) " +
            "FROM chars c LEFT JOIN accounts a ON a.id = c.accid LEFT JOIN char_stats s ON s.charid = c.charid ORDER BY c.charname",
            r => new CharacterSummary(r.GetUInt32(0), r.GetString(1), r.GetString(2), Convert.ToInt32(r.GetValue(3)), Convert.ToInt32(r.GetValue(4))),
            cancellationToken: cancellationToken);

    /// <summary>True while the game server has a session for the character (it would overwrite any edit).</summary>
    public async Task<bool> IsOnlineAsync(uint charId, CancellationToken cancellationToken = default)
    {
        try
        {
            return Convert.ToInt64(await database.ScalarAsync("SELECT COUNT(*) FROM accounts_sessions WHERE charid = @id", Id(charId), cancellationToken)) > 0;
        }
        catch (MySqlException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------ inventory and gil

    public async Task<uint> GetGilAsync(uint charId, CancellationToken cancellationToken = default) =>
        Convert.ToUInt32(await database.ScalarAsync(
            "SELECT COALESCE(SUM(quantity), 0) FROM char_inventory WHERE charid = @id AND location = 0 AND slot = 0 AND itemId = @gil",
            Args(charId, ("@gil", GilItemId)), cancellationToken));

    /// <summary>Gil is the currency item in inventory slot 0.</summary>
    public Task SetGilAsync(uint charId, uint gil, CancellationToken cancellationToken = default) =>
        database.ExecuteAsync(
            "INSERT INTO char_inventory (charid, location, slot, itemId, quantity) VALUES (@id, 0, 0, @gil, @amount) " +
            "ON DUPLICATE KEY UPDATE itemId = @gil, quantity = @amount",
            Args(charId, ("@gil", GilItemId), ("@amount", Math.Min(gil, MaxGil))), cancellationToken);

    public Task<IReadOnlyList<InventoryItem>> GetInventoryAsync(uint charId, CancellationToken cancellationToken = default) =>
        database.QueryAsync(
            "SELECT i.slot, i.itemId, COALESCE(b.name, CONCAT('item #', i.itemId)), i.quantity, " +
            "EXISTS(SELECT 1 FROM char_equip e WHERE e.charid = i.charid AND e.containerid = 0 AND e.slotid = i.slot) " +
            "FROM char_inventory i LEFT JOIN item_basic b ON b.itemid = i.itemId " +
            "WHERE i.charid = @id AND i.location = 0 AND i.slot > 0 ORDER BY i.slot",
            r => new InventoryItem(Convert.ToInt32(r.GetValue(0)), Convert.ToInt32(r.GetValue(1)), PrettyItem(r.GetString(2)), Convert.ToUInt32(r.GetValue(3)), Convert.ToInt64(r.GetValue(4)) != 0),
            Id(charId), cancellationToken);

    public async Task<int> GetInventoryCapacityAsync(uint charId, CancellationToken cancellationToken = default) =>
        Convert.ToInt32(await database.ScalarAsync("SELECT COALESCE(MAX(inventory), 30) FROM char_storage WHERE charid = @id", Id(charId), cancellationToken) ?? 30);

    /// <summary>Items that can be handed out: everything except linkshells (they need linkshell data) and gil itself.</summary>
    public Task<IReadOnlyList<ItemInfo>> SearchItemsAsync(string text, int limit = 200, CancellationToken cancellationToken = default)
    {
        var pattern = "%" + text.Trim().Replace(' ', '_').Replace("%", "").Replace("'", "") + "%";
        return database.QueryAsync(
            "SELECT itemid, name, stackSize, flags FROM item_basic " +
            "WHERE (name LIKE @p OR sortname LIKE @p) AND type NOT IN (@ls, @cur) AND itemid <> @gil ORDER BY name LIMIT @limit",
            r => ToItemInfo(r),
            new Dictionary<string, object?> { ["@p"] = pattern, ["@ls"] = LinkshellType, ["@cur"] = CurrencyType, ["@gil"] = GilItemId, ["@limit"] = limit },
            cancellationToken);
    }

    /// <summary>Puts an item stack in the first free inventory slot. Returns the slot used.</summary>
    public async Task<int> AddItemAsync(uint charId, int itemId, int quantity, CancellationToken cancellationToken = default)
    {
        var item = (await database.QueryAsync(
            "SELECT itemid, name, stackSize, flags FROM item_basic WHERE itemid = @item AND type NOT IN (@ls, @cur) AND itemid <> @gil",
            ToItemInfo,
            new Dictionary<string, object?> { ["@item"] = itemId, ["@ls"] = LinkshellType, ["@cur"] = CurrencyType, ["@gil"] = GilItemId },
            cancellationToken)).FirstOrDefault() ?? throw new InvalidOperationException($"Item #{itemId} can't be added.");

        if (item.Rare && Convert.ToInt64(await database.ScalarAsync(
                "SELECT COUNT(*) FROM char_inventory WHERE charid = @id AND itemId = @item", Args(charId, ("@item", itemId)), cancellationToken)) > 0)
        {
            throw new InvalidOperationException($"{item.Name} is a Rare item and this character already has one.");
        }

        var capacity = await GetInventoryCapacityAsync(charId, cancellationToken);
        var used = (await database.QueryAsync(
            "SELECT slot FROM char_inventory WHERE charid = @id AND location = 0", r => Convert.ToInt32(r.GetValue(0)), Id(charId), cancellationToken)).ToHashSet();
        var slot = Enumerable.Range(1, capacity).FirstOrDefault(s => !used.Contains(s));
        if (slot == 0)
        {
            throw new InvalidOperationException($"The inventory is full ({capacity} of {capacity}). Remove something first.");
        }

        await database.ExecuteAsync(
            "INSERT INTO char_inventory (charid, location, slot, itemId, quantity) VALUES (@id, 0, @slot, @item, @qty)",
            Args(charId, ("@slot", slot), ("@item", itemId), ("@qty", Math.Clamp(quantity, 1, Math.Max(1, item.StackSize)))),
            cancellationToken);
        return slot;
    }

    public async Task RemoveItemAsync(uint charId, int slot, CancellationToken cancellationToken = default)
    {
        if (slot <= 0)
        {
            throw new InvalidOperationException("Use the gil box to change gil.");
        }

        if (Convert.ToInt64(await database.ScalarAsync(
                "SELECT COUNT(*) FROM char_equip WHERE charid = @id AND containerid = 0 AND slotid = @slot", Args(charId, ("@slot", slot)), cancellationToken)) > 0)
        {
            throw new InvalidOperationException("That item is equipped. Unequip it in game first, so the character isn't left wearing an item that no longer exists.");
        }

        await database.ExecuteAsync("DELETE FROM char_inventory WHERE charid = @id AND location = 0 AND slot = @slot", Args(charId, ("@slot", slot)), cancellationToken);
    }

    // ------------------------------------------------------------ jobs

    public async Task<IReadOnlyList<JobLevel>> GetJobsAsync(uint charId, CancellationToken cancellationToken = default)
    {
        var columns = string.Join(", ", JobColumns.Select(j => j.Column));
        var rows = await database.QueryAsync(
            $"SELECT unlocked, {columns} FROM char_jobs WHERE charid = @id",
            r => Enumerable.Range(0, JobColumns.Count + 1).Select(i => Convert.ToInt64(r.GetValue(i))).ToArray(),
            Id(charId), cancellationToken);
        var values = rows.FirstOrDefault() ?? throw new InvalidOperationException("This character has no job data.");
        var unlocked = values[0];
        return JobColumns.Select((job, i) => new JobLevel(job.Id, job.Column, (int)values[i + 1], (unlocked & (1L << job.Id)) != 0)).ToList();
    }

    /// <summary>
    /// Writes job levels and unlocks. EXP toward the next level is reset for changed jobs, and the level cap from
    /// limit breaks (genkai) is raised if needed so the character can actually hold the new levels.
    /// </summary>
    public async Task SetJobsAsync(uint charId, IReadOnlyList<JobLevel> jobs, int maxLevel, CancellationToken cancellationToken = default)
    {
        var before = (await GetJobsAsync(charId, cancellationToken)).ToDictionary(j => j.JobId);
        await using var connection = await database.OpenAsync(cancellationToken: cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        long unlocked;
        await using (var read = new MySqlCommand("SELECT unlocked FROM char_jobs WHERE charid = @id", connection, transaction))
        {
            read.Parameters.AddWithValue("@id", charId);
            unlocked = Convert.ToInt64(await read.ExecuteScalarAsync(cancellationToken));
        }

        var sets = new List<string>();
        var expResets = new List<string>();
        await using var update = new MySqlCommand { Connection = connection, Transaction = transaction };
        foreach (var job in jobs)
        {
            var column = JobColumns.First(j => j.Id == job.JobId).Column; // whitelisted
            var level = job.Unlocked ? Math.Clamp(job.Level, 1, maxLevel) : Math.Clamp(job.Level, 0, maxLevel);
            unlocked = job.Unlocked ? unlocked | (1L << job.JobId) : unlocked & ~(1L << job.JobId);
            sets.Add($"`{column}` = @{column}");
            update.Parameters.AddWithValue("@" + column, level);
            if (before.TryGetValue(job.JobId, out var old) && old.Level != level)
            {
                expResets.Add($"`{column}` = 0");
            }
        }

        var highest = jobs.Select(j => Math.Clamp(j.Level, 0, maxLevel)).DefaultIfEmpty(0).Max();
        update.CommandText = $"UPDATE char_jobs SET {string.Join(", ", sets)}, unlocked = @unlocked, genkai = GREATEST(genkai, @genkai) WHERE charid = @id";
        update.Parameters.AddWithValue("@unlocked", unlocked);
        update.Parameters.AddWithValue("@genkai", Math.Min(highest, maxLevel));
        update.Parameters.AddWithValue("@id", charId);
        await update.ExecuteNonQueryAsync(cancellationToken);

        // A character raised to 75 here skipped the limit break quests, and so the Limit Breaker that merit mode needs.
        if (highest >= 75)
        {
            byte[]? keyItems;
            await using (var read = new MySqlCommand("SELECT keyitems FROM chars WHERE charid = @id", connection, transaction))
            {
                read.Parameters.AddWithValue("@id", charId);
                keyItems = await read.ExecuteScalarAsync(cancellationToken) as byte[];
            }

            if (!KeyItemBlob.Has(keyItems, LimitBreaker))
            {
                await using var write = new MySqlCommand("UPDATE chars SET keyitems = @keyitems WHERE charid = @id", connection, transaction);
                write.Parameters.AddWithValue("@keyitems", KeyItemBlob.Set(keyItems, [LimitBreaker], owned: true));
                write.Parameters.AddWithValue("@id", charId);
                await write.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        if (expResets.Count > 0)
        {
            await using var exp = new MySqlCommand($"UPDATE char_exp SET {string.Join(", ", expResets)} WHERE charid = @id", connection, transaction);
            exp.Parameters.AddWithValue("@id", charId);
            await exp.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    // ------------------------------------------------------------ fame

    public async Task<IReadOnlyDictionary<string, int>> GetFameAsync(uint charId, CancellationToken cancellationToken = default)
    {
        var columns = FameRegions.Select(f => f.Column).ToList();
        var rows = await database.QueryAsync(
            $"SELECT {string.Join(", ", columns)} FROM char_profile WHERE charid = @id",
            r => columns.Select((c, i) => (c, Convert.ToInt32(r.GetValue(i)))).ToDictionary(x => x.c, x => x.Item2),
            Id(charId), cancellationToken);
        return rows.FirstOrDefault() ?? columns.ToDictionary(c => c, _ => 0);
    }

    public Task SetFameAsync(uint charId, IReadOnlyDictionary<string, int> pointsByColumn, CancellationToken cancellationToken = default)
    {
        var allowed = FameRegions.Select(f => f.Column).ToHashSet();
        var changes = pointsByColumn.Where(p => allowed.Contains(p.Key)).ToList();
        if (changes.Count == 0)
        {
            return Task.CompletedTask;
        }

        var args = Id(charId);
        foreach (var (column, points) in changes)
        {
            args["@" + column] = Math.Clamp(points, 0, ushort.MaxValue);
        }

        return database.ExecuteAsync(
            $"UPDATE char_profile SET {string.Join(", ", changes.Select(c => $"`{c.Key}` = @{c.Key}"))} WHERE charid = @id",
            args, cancellationToken);
    }

    // ------------------------------------------------------------ quests

    public async Task<byte[]> GetQuestLogAsync(uint charId, CancellationToken cancellationToken = default) =>
        await database.ScalarAsync("SELECT quests FROM chars WHERE charid = @id", Id(charId), cancellationToken) as byte[] ?? [];

    /// <summary>
    /// Sets quest states. Quests reset or completed also lose their in-progress variables (Quest[area][id]...),
    /// as the game's own quest framework does; accepted quests keep theirs.
    /// </summary>
    public async Task SetQuestStatesAsync(uint charId, IReadOnlyList<(int Area, int Quest, QuestState State)> changes, CancellationToken cancellationToken = default)
    {
        if (changes.Count == 0)
        {
            return;
        }

        var blob = await GetQuestLogAsync(charId, cancellationToken);
        foreach (var (area, quest, state) in changes)
        {
            blob = QuestLogBlob.Set(blob, area, quest, state);
        }

        await using var connection = await database.OpenAsync(cancellationToken: cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var write = new MySqlCommand("UPDATE chars SET quests = @blob WHERE charid = @id", connection, transaction))
        {
            write.Parameters.AddWithValue("@blob", blob);
            write.Parameters.AddWithValue("@id", charId);
            await write.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var (area, quest, _) in changes.Where(c => c.State != QuestState.Accepted))
        {
            await using var clear = new MySqlCommand("DELETE FROM char_vars WHERE charid = @id AND varname LIKE @prefix", connection, transaction);
            clear.Parameters.AddWithValue("@id", charId);
            clear.Parameters.AddWithValue("@prefix", $"Quest[{area}][{quest}]%");
            await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    // ------------------------------------------------------------ home points

    public async Task<byte[]?> GetHomePointsAsync(uint charId, CancellationToken cancellationToken = default) =>
        await database.ScalarAsync("SELECT homepoints FROM char_unlocks WHERE charid = @id", Id(charId), cancellationToken) as byte[];

    public async Task SetHomePointsAsync(uint charId, IEnumerable<int> indices, bool registered, CancellationToken cancellationToken = default)
    {
        var blob = HomePointBlob.Set(await GetHomePointsAsync(charId, cancellationToken), indices, registered);
        await database.ExecuteAsync(
            "INSERT INTO char_unlocks (charid, homepoints) VALUES (@id, @blob) ON DUPLICATE KEY UPDATE homepoints = @blob",
            Args(charId, ("@blob", blob)), cancellationToken);
    }

    // ------------------------------------------------------------ storage

    /// <summary>The largest container the game client shows.</summary>
    public const int MaxContainerSize = 80;

    private const string LockerExpiryVar = "mog-locker-expiry-timestamp";
    private const string LockerAccessVar = "mog-locker-access-type";

    public async Task<StorageSizes> GetStorageAsync(uint charId, CancellationToken cancellationToken = default)
    {
        var leased = Convert.ToInt64(await database.ScalarAsync(
            "SELECT COUNT(*) FROM char_vars WHERE charid = @id AND varname = @var AND value > 0", Args(charId, ("@var", LockerExpiryVar)), cancellationToken)) > 0;
        var rows = await database.QueryAsync(
            "SELECT inventory, safe, locker, satchel, sack, `case`, " +
            "LEAST(wardrobe, wardrobe2, wardrobe3, wardrobe4, wardrobe5, wardrobe6, wardrobe7, wardrobe8) FROM char_storage WHERE charid = @id",
            r => new StorageSizes(Convert.ToInt32(r.GetValue(0)), Convert.ToInt32(r.GetValue(1)), Convert.ToInt32(r.GetValue(2)), leased,
                Convert.ToInt32(r.GetValue(3)), Convert.ToInt32(r.GetValue(4)), Convert.ToInt32(r.GetValue(5)), Convert.ToInt32(r.GetValue(6))),
            Id(charId), cancellationToken);
        return rows.FirstOrDefault() ?? new StorageSizes(30, 50, 0, leased, 0, 0, 80, 80);
    }

    /// <summary>
    /// Makes every container 80 slots: Gobbie bag, Mog Safe (and Safe 2), Mog Locker, Satchel, Sack, Case and the
    /// wardrobes. The Mog Locker also needs a lease (moghouse.lua keeps it in char vars), so it gets an all-areas
    /// lease that runs to the end of the server's timestamp range. The Mog House "Storage" container is sized by
    /// the furniture placed there, so it isn't changed.
    /// </summary>
    public async Task UnlockAllStorageAsync(uint charId, CancellationToken cancellationToken = default)
    {
        await using var connection = await database.OpenAsync(cancellationToken: cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        string[] columns = ["inventory", "safe", "locker", "satchel", "sack", "`case`", "wardrobe", "wardrobe2", "wardrobe3", "wardrobe4", "wardrobe5", "wardrobe6", "wardrobe7", "wardrobe8"];
        await using (var storage = new MySqlCommand(
            $"INSERT INTO char_storage (charid, {string.Join(", ", columns)}) VALUES (@id{string.Concat(columns.Select(_ => ", @max"))}) " +
            $"ON DUPLICATE KEY UPDATE {string.Join(", ", columns.Select(c => $"{c} = @max"))}", connection, transaction))
        {
            storage.Parameters.AddWithValue("@id", charId);
            storage.Parameters.AddWithValue("@max", MaxContainerSize);
            await storage.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var lease = new MySqlCommand(
            "REPLACE INTO char_vars (charid, varname, value, expiry) VALUES (@id, @expiryVar, @forever, 0), (@id, @accessVar, 1, 0)", connection, transaction))
        {
            lease.Parameters.AddWithValue("@id", charId);
            lease.Parameters.AddWithValue("@expiryVar", LockerExpiryVar);
            lease.Parameters.AddWithValue("@accessVar", LockerAccessVar);
            lease.Parameters.AddWithValue("@forever", int.MaxValue);
            await lease.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    // ------------------------------------------------------------ abilities

    // char_jobs.unlocked bit 0 is the sub job (what the sub job quests' unlockJob(0) sets).
    private const long SubJobBit = 1;

    /// <summary>
    /// chars.weaponskills is LandSandBoat's learned-weapon-skill bitset (xi::bitset&lt;64&gt;: bit n in byte n/8,
    /// bit n%8), indexed by weapon_skills.unlock_id 1-63: the quest, relic, mythic and empyrean weapon skills.
    /// Learning one doesn't lift its job and skill-level requirements.
    /// </summary>
    internal static readonly byte[] AllWeaponSkills = [0xFE, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>xi.keyItem.CHOCOBO_LICENSE: lets a character hire a chocobo, so it goes with the mounts.</summary>
    public const int ChocoboLicense = 138;

    /// <summary>xi.keyItem.LIMIT_BREAKER: with a level-75 job, lets a character switch to merit mode (limit points).</summary>
    public const int LimitBreaker = 606;

    /// <param name="keyItemSets">Every map's and mount's key item id, from <see cref="GameCatalog"/>.</param>
    public async Task<AbilityUnlocks> GetAbilityUnlocksAsync(uint charId, KeyItemSets keyItemSets, CancellationToken cancellationToken = default)
    {
        var mapKeyItems = keyItemSets.Maps;
        var subJob = (Convert.ToInt64(await database.ScalarAsync("SELECT unlocked FROM char_jobs WHERE charid = @id", Id(charId), cancellationToken) ?? 0) & SubJobBit) != 0;
        var dualWield = Convert.ToInt64(await database.ScalarAsync(
            "SELECT COUNT(*) FROM char_vars WHERE charid = @id AND varname = @var AND value = 1", Args(charId, ("@var", LocalXiModule.DualWieldVar)), cancellationToken)) > 0;
        var learned = await database.ScalarAsync("SELECT weaponskills FROM chars WHERE charid = @id", Id(charId), cancellationToken) as byte[];
        var keyItems = await database.ScalarAsync("SELECT keyitems FROM chars WHERE charid = @id", Id(charId), cancellationToken) as byte[];
        var allMaps = mapKeyItems.Count > 0 && mapKeyItems.All(map => KeyItemBlob.Has(keyItems, map));
        var allMounts = keyItemSets.Mounts.Count > 0 && keyItemSets.Mounts.All(mount => KeyItemBlob.Has(keyItems, mount));
        return new AbilityUnlocks(subJob, dualWield, HasAllWeaponSkills(learned), allMaps, allMounts);
    }

    internal static bool HasAllWeaponSkills(byte[]? learned) =>
        learned is { Length: >= 8 } && AllWeaponSkills.Select((bits, i) => (learned[i] & bits) == bits).All(set => set);

    /// <summary>
    /// Applies the switches. Weapon skills, maps and mounts are only written when their switch changes: on gives all
    /// of them, off takes all of them away (including any earned or bought in game). The chocobo license comes with
    /// the mounts but stays when they're taken away, as it's normally earned by a quest.
    /// </summary>
    public async Task SetAbilityUnlocksAsync(uint charId, AbilityUnlocks unlocks, KeyItemSets keyItemSets, CancellationToken cancellationToken = default)
    {
        var mapKeyItems = keyItemSets.Maps;
        var before = await GetAbilityUnlocksAsync(charId, keyItemSets, cancellationToken);
        var keyItems = await database.ScalarAsync("SELECT keyitems FROM chars WHERE charid = @id", Id(charId), cancellationToken) as byte[];
        await using var connection = await database.OpenAsync(cancellationToken: cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var subJob = new MySqlCommand("UPDATE char_jobs SET unlocked = IF(@on, unlocked | @bit, unlocked & ~@bit) WHERE charid = @id", connection, transaction))
        {
            subJob.Parameters.AddWithValue("@on", unlocks.SubJob);
            subJob.Parameters.AddWithValue("@bit", SubJobBit);
            subJob.Parameters.AddWithValue("@id", charId);
            await subJob.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var dualWield = new MySqlCommand(unlocks.DualWield
                         ? "REPLACE INTO char_vars (charid, varname, value, expiry) VALUES (@id, @var, 1, 0)"
                         : "DELETE FROM char_vars WHERE charid = @id AND varname = @var", connection, transaction))
        {
            dualWield.Parameters.AddWithValue("@id", charId);
            dualWield.Parameters.AddWithValue("@var", LocalXiModule.DualWieldVar);
            await dualWield.ExecuteNonQueryAsync(cancellationToken);
        }

        if (unlocks.AllWeaponSkills != before.AllWeaponSkills)
        {
            await using var weaponSkills = new MySqlCommand("UPDATE chars SET weaponskills = @learned WHERE charid = @id", connection, transaction);
            weaponSkills.Parameters.AddWithValue("@learned", unlocks.AllWeaponSkills ? AllWeaponSkills : new byte[AllWeaponSkills.Length]);
            weaponSkills.Parameters.AddWithValue("@id", charId);
            await weaponSkills.ExecuteNonQueryAsync(cancellationToken);
        }

        var updatedKeyItems = keyItems;
        if (unlocks.AllMaps != before.AllMaps && mapKeyItems.Count > 0)
        {
            updatedKeyItems = KeyItemBlob.Set(updatedKeyItems, mapKeyItems, unlocks.AllMaps);
        }

        if (unlocks.AllMounts != before.AllMounts && keyItemSets.Mounts.Count > 0)
        {
            updatedKeyItems = KeyItemBlob.Set(updatedKeyItems, keyItemSets.Mounts, unlocks.AllMounts);
            if (unlocks.AllMounts)
            {
                updatedKeyItems = KeyItemBlob.Set(updatedKeyItems, [ChocoboLicense], owned: true);
            }
        }

        if (!ReferenceEquals(updatedKeyItems, keyItems))
        {
            await using var write = new MySqlCommand("UPDATE chars SET keyitems = @keyitems WHERE charid = @id", connection, transaction);
            write.Parameters.AddWithValue("@keyitems", updatedKeyItems);
            write.Parameters.AddWithValue("@id", charId);
            await write.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    // ------------------------------------------------------------ crafting

    /// <summary>Fishing and the eight synthesis crafts (xi.skill 48-56), in the game's menu order.</summary>
    public static readonly IReadOnlyList<(int SkillId, string Name)> Crafts =
    [
        (48, "Fishing"), (49, "Woodworking"), (50, "Smithing"), (51, "Goldsmithing"), (52, "Clothcraft"),
        (53, "Leathercraft"), (54, "Bonecraft"), (55, "Alchemy"), (56, "Cooking"),
    ];

    /// <summary>Guild ranks by xi.craftRank value.</summary>
    public static readonly IReadOnlyList<string> CraftRanks =
    [
        "Amateur", "Recruit", "Initiate", "Novice", "Apprentice", "Journeyman", "Craftsman", "Artisan", "Adept", "Veteran",
        "Expert", "Authority", "Luminary", "Master", "Grandmaster", "Legend",
    ];

    /// <summary>Highest craft level: 100 (Veteran) in the level-75 era, 110 (Expert) today.</summary>
    public static int MaxCraftLevel(bool classic) => classic ? 100 : 110;

    /// <summary>
    /// The guild rank that goes with a level. Each rank allows ten levels (Amateur 0-10, Recruit 10-20 ...), so a
    /// character at a rank's limit gets the next rank and can keep skilling up, as if it had passed the guild test;
    /// at the era's top level it gets the rank that caps there.
    /// </summary>
    public static int CraftRankFor(int level, bool classic) => Math.Clamp(level / 10, 0, MaxCraftLevel(classic) / 10 - 1);

    // char_skills.value holds tenths of a level (skill 25.3 = 253), like the !setskill command writes.
    public async Task<IReadOnlyList<CraftSkill>> GetCraftsAsync(uint charId, CancellationToken cancellationToken = default)
    {
        var stored = (await database.QueryAsync(
            $"SELECT skillid, value, `rank` FROM char_skills WHERE charid = @id AND skillid IN ({string.Join(", ", Crafts.Select(c => c.SkillId))})",
            r => (Id: Convert.ToInt32(r.GetValue(0)), Value: Convert.ToInt32(r.GetValue(1)), Rank: Convert.ToInt32(r.GetValue(2))),
            Id(charId), cancellationToken)).ToDictionary(s => s.Id);
        return Crafts.Select(c => stored.TryGetValue(c.SkillId, out var s)
                ? new CraftSkill(c.SkillId, c.Name, s.Value / 10, s.Rank)
                : new CraftSkill(c.SkillId, c.Name, 0, 0))
            .ToList();
    }

    /// <summary>Sets whole craft levels (any tenths are dropped) and the matching guild ranks.</summary>
    public async Task SetCraftsAsync(uint charId, IEnumerable<(int SkillId, int Level)> levels, bool classic, CancellationToken cancellationToken = default)
    {
        var allowed = Crafts.Select(c => c.SkillId).ToHashSet();
        var changes = levels.Where(l => allowed.Contains(l.SkillId)).ToList();
        if (changes.Count == 0)
        {
            return;
        }

        await using var connection = await database.OpenAsync(cancellationToken: cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        foreach (var (skillId, level) in changes)
        {
            var clamped = Math.Clamp(level, 0, MaxCraftLevel(classic));
            await using var write = new MySqlCommand(
                "INSERT INTO char_skills (charid, skillid, value, `rank`) VALUES (@id, @skill, @value, @rank) " +
                "ON DUPLICATE KEY UPDATE value = @value, `rank` = @rank", connection, transaction);
            write.Parameters.AddWithValue("@id", charId);
            write.Parameters.AddWithValue("@skill", skillId);
            write.Parameters.AddWithValue("@value", clamped * 10);
            write.Parameters.AddWithValue("@rank", CraftRankFor(clamped, classic));
            await write.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    // ------------------------------------------------------------ spells and trusts

    /// <summary>spell_list groups players learn spells from (xi.magic.spellGroup), in menu order.</summary>
    public static readonly IReadOnlyList<(int Group, string Name)> SpellGroups =
    [
        (6, "White Magic"), (2, "Black Magic"), (3, "Blue Magic"), (4, "Ninjutsu"), (1, "Songs"), (5, "Summoning"), (7, "Geomancy"),
    ];

    public const int TrustGroup = 8;

    // Spells no job can learn (monster-only abilities and unused entries) have every job level at zero.
    private const string PlayerSpells = "HEX(s.jobs) <> REPEAT('0', 44)";

    public async Task<IReadOnlyList<SpellGroupCount>> GetSpellCountsAsync(uint charId, CancellationToken cancellationToken = default)
    {
        var counts = (await database.QueryAsync(
            $"SELECT s.`group`, COUNT(*), COUNT(c.spellid) FROM spell_list s " +
            $"LEFT JOIN char_spells c ON c.spellid = s.spellid AND c.charid = @id WHERE {PlayerSpells} GROUP BY s.`group`",
            r => (Group: Convert.ToInt32(r.GetValue(0)), Total: Convert.ToInt32(r.GetValue(1)), Learned: Convert.ToInt32(r.GetValue(2))),
            Id(charId), cancellationToken)).ToDictionary(c => c.Group);
        return SpellGroups.Append((Group: TrustGroup, Name: "Trusts"))
            .Select(g => counts.TryGetValue(g.Group, out var c) ? new SpellGroupCount(g.Group, g.Name, c.Total, c.Learned) : new SpellGroupCount(g.Group, g.Name, 0, 0))
            .ToList();
    }

    /// <summary>
    /// Learns every player spell in the given groups. Spells from expansions a classic world switches off stay
    /// stored but unused: the server only loads learned spells whose content is enabled (LoadFromCharSpellsSQL).
    /// Returns how many spells were new.
    /// </summary>
    public Task<int> LearnSpellGroupsAsync(uint charId, IEnumerable<int> groups, CancellationToken cancellationToken = default)
    {
        var allowed = SpellGroups.Select(g => g.Group).Append(TrustGroup).ToHashSet();
        var chosen = groups.Where(allowed.Contains).Distinct().ToList();
        if (chosen.Count == 0)
        {
            return Task.FromResult(0);
        }

        return database.ExecuteAsync(
            $"INSERT IGNORE INTO char_spells (charid, spellid) SELECT @id, s.spellid FROM spell_list s " +
            $"WHERE s.`group` IN ({string.Join(", ", chosen)}) AND {PlayerSpells}",
            Id(charId), cancellationToken);
    }

    // ------------------------------------------------------------ GM

    /// <summary>The highest level LandSandBoat's chat commands ask for (cmdprops permission in scripts/commands).</summary>
    public const int MaxGmLevel = 5;

    /// <summary>Judge's helm, cuirass, gauntlets, cuisses and greaves: the GM outfit (item_basic flags GM_ONLY).</summary>
    public static readonly IReadOnlyList<int> JudgeOutfit = [12523, 12551, 12679, 12807, 12935];

    /// <summary>
    /// chars.settings holds the client's saved config (SAVE_CONF in LandSandBoat's common/mmo.h);
    /// bit 26 is NewAdventurerOffFlg. The server sets it after NEW_ADVENTURER_PLAYTIME_LIMIT hours. Bits 24 and 25 are
    /// MentorUnlockedFlg and MentorFlg: the mentor icon shows by the name, to the player and everyone around them, while
    /// MentorFlg is on. The server only lets the flag stay on if chars.mentor is set too (what !setmentor does).
    /// </summary>
    private const long SettingNewAdventurerOff = 1L << 26;

    private const long SettingMentor = (1L << 24) | (1L << 25);

    public async Task<int> GetGmLevelAsync(uint charId, CancellationToken cancellationToken = default) =>
        Convert.ToInt32(await database.ScalarAsync("SELECT gmlevel FROM chars WHERE charid = @id", Id(charId), cancellationToken) ?? 0);

    public async Task<GmSettings> GetGmSettingsAsync(uint charId, CancellationToken cancellationToken = default)
    {
        var rows = await database.QueryAsync(
            "SELECT c.gmlevel, COALESCE(f.gmModeEnabled, 0), c.settings, c.mentor FROM chars c LEFT JOIN char_flags f ON f.charid = c.charid WHERE c.charid = @id",
            r =>
            {
                var settings = Convert.ToInt64(r.GetValue(2));
                return new GmSettings(
                    Convert.ToInt32(r.GetValue(0)),
                    Convert.ToInt32(r.GetValue(1)) != 0,
                    (settings & SettingNewAdventurerOff) == 0,
                    Convert.ToInt32(r.GetValue(3)) > 0 && (settings & (1L << 25)) != 0);
            },
            Id(charId), cancellationToken);
        return rows.FirstOrDefault() ?? new GmSettings(0, false, true);
    }

    /// <summary>
    /// Sets the GM level (0 = player), whether GM mode (the GM icon and name colour, what !togglegm switches) is on
    /// at login, whether the New Adventurer "?" shows, and the mentor icon (only a look: the character becomes a mentor
    /// that has /mentor switched on, which changes nothing else for them). A player can't be in GM mode or hidden, so
    /// level 0 switches both off.
    /// </summary>
    public async Task SetGmSettingsAsync(uint charId, GmSettings settings, CancellationToken cancellationToken = default)
    {
        var level = Math.Clamp(settings.Level, 0, MaxGmLevel);
        var gmMode = level > 0 && settings.GmMode;
        await database.ExecuteAsync(
            "UPDATE chars SET gmlevel = @level, " +
            "settings = IF(@mentor, settings | @mentorBits, settings & ~@mentorBits), mentor = IF(@mentor, 1, 0) WHERE charid = @id",
            Args(charId, ("@level", level), ("@mentor", settings.Mentor), ("@mentorBits", SettingMentor)), cancellationToken);
        await database.ExecuteAsync(
            "UPDATE chars SET settings = IF(@newAdventurer, settings & ~@bit, settings | @bit) WHERE charid = @id",
            Args(charId, ("@newAdventurer", settings.NewAdventurer), ("@bit", SettingNewAdventurerOff)), cancellationToken);
        await database.ExecuteAsync(
            "INSERT INTO char_flags (charid, gmModeEnabled, gmHiddenEnabled) VALUES (@id, @mode, 0) " +
            "ON DUPLICATE KEY UPDATE gmModeEnabled = @mode, gmHiddenEnabled = IF(@level = 0, 0, gmHiddenEnabled)",
            Args(charId, ("@level", level), ("@mode", gmMode ? 1 : 0)), cancellationToken);
        if (level == 0)
        {
            // !hide keeps its own toggle state in this char var.
            await database.ExecuteAsync("DELETE FROM char_vars WHERE charid = @id AND varname = 'GMHidden'", Id(charId), cancellationToken);
        }
    }

    /// <summary>Adds the pieces of the Judge's outfit the character doesn't already own. Returns how many were added.</summary>
    public async Task<int> AddJudgeOutfitAsync(uint charId, CancellationToken cancellationToken = default)
    {
        if (await GetGmLevelAsync(charId, cancellationToken) == 0)
        {
            throw new InvalidOperationException("The Judge's outfit is GM-only gear. Set a GM level for this character first.");
        }

        var owned = (await database.QueryAsync(
            "SELECT DISTINCT itemId FROM char_inventory WHERE charid = @id", r => Convert.ToInt32(r.GetValue(0)), Id(charId), cancellationToken)).ToHashSet();
        var missing = JudgeOutfit.Where(id => !owned.Contains(id)).ToList();

        var capacity = await GetInventoryCapacityAsync(charId, cancellationToken);
        var used = Convert.ToInt32(await database.ScalarAsync(
            "SELECT COUNT(*) FROM char_inventory WHERE charid = @id AND location = 0 AND slot BETWEEN 1 AND @capacity",
            Args(charId, ("@capacity", capacity)), cancellationToken));
        if (capacity - used < missing.Count)
        {
            throw new InvalidOperationException($"The outfit needs {missing.Count} free inventory slots and there are {capacity - used}. Remove something first.");
        }

        foreach (var itemId in missing)
        {
            await AddItemAsync(charId, itemId, 1, cancellationToken);
        }

        return missing.Count;
    }

    // ------------------------------------------------------------ helpers

    private static ItemInfo ToItemInfo(MySqlDataReader r)
    {
        var flags = Convert.ToInt64(r.GetValue(3));
        return new ItemInfo(Convert.ToInt32(r.GetValue(0)), PrettyItem(r.GetString(1)), Convert.ToInt32(r.GetValue(2)),
            (flags & FlagRare) != 0 && (flags & FlagNoRareCheck) == 0, (flags & FlagEx) != 0, (flags & FlagGmOnly) != 0);
    }

    /// <summary>item_basic names are lower_snake_case ("pile_of_chocobo_bedding").</summary>
    public static string PrettyItem(string name) =>
        string.Join(' ', name.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));

    private static Dictionary<string, object?> Id(uint charId) => new() { ["@id"] = charId };

    private static Dictionary<string, object?> Args(uint charId, params (string Name, object? Value)[] extra)
    {
        var args = Id(charId);
        foreach (var (name, value) in extra)
        {
            args[name] = value;
        }

        return args;
    }
}
