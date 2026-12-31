#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.Linq;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEditor;
using TMPro;
using Object = UnityEngine.Object;

[InitializeOnLoad]
static class PotionSyncChecks
{
    const string D = "Builds/PotionSyncChecks/";
    static bool replay;
    static string Report => replay ? "Builds/Catalog/potion.txt" : D + "results.txt";
    static int total;
    static MemoryStream wire;
    static GameServerConnection conn;
    static InventoryUI inv;
    static PlayerStatsUI stats;
    static InventorySlotUI[] slots;
    static string[] names =
    {
        "Health Potion",
        "Mana Potion",
        "Instant Health Potion",
        "Mana Regeneration Potion"
    };
    static int[] ids =
    {
        2001,
        2002,
        2005,
        2006
    };
    const string Catalog = "1|3000|4|2001|Health Potion|0|1|50|10|1000|500|10000|0|30000||2002|Mana Potion|1|0|150|0|0|150|0|0|15000||2005|Instant Health Potion|0|0|300|0|0|300|0|0|15000||2006|Mana Regeneration Potion|1|1|25|10|1000|250|10000|0|30000|";
    const string Modified = "1|5000|4|2001|Health Potion|0|1|50|10|1000|500|10000|0|30000|RED|2002|Mana Potion|1|0|150|0|0|150|0|0|15000||2005|Instant Health Potion|0|0|500|0|0|500|0|6000|20000|RED|2006|Mana Regeneration Potion|1|1|25|10|1000|250|10000|0|30000|";
    static string Snapshot(int seq, int global = 0, int hp = 0, int group = 0, int instant = 0) => $"1|{seq}|{global}|4|2001|{hp}|{group}|2002|0|0|2005|{instant}|{group}|2006|0|0";
    [MenuItem("Tools/Aetheia/Run isolated potion checks")]
    static void StartChecks()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != "Assets/_Recovery/0.unity")
            throw new InvalidOperationException("Open Assets/_Recovery/0.unity in Edit Mode first.");
        Directory.CreateDirectory(D);
        SessionState.SetBool("PotionSyncChecks", true);
        EditorApplication.EnterPlaymode();
    }

    static PotionSyncChecks()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("PotionSyncChecks", false))
                EditorApplication.update += Poll;
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                EditorApplication.update -= Poll;
                SessionState.SetBool("PotionSyncChecks", false);
            }
        };
    }

    static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;
        if (!EditorApplication.isPlaying || !SessionState.GetBool("PotionSyncChecks", false) || Time.frameCount < 10 || !GameServerConnection.Instance || !LoginManager.Instance)
            return;
        SessionState.SetBool("PotionSyncChecks", false);
        EditorApplication.update -= Poll;
        replay = SessionState.GetBool("PotionReplay", false);
        SessionState.EraseBool("PotionReplay");
        total = 0;
        File.WriteAllText(Report, "Isolated Unity Play Mode / simulated frames\n");
        conn = GameServerConnection.Instance;
        conn.StartCoroutine(Execute());
    }

    static IEnumerator Execute()
    {
        var iter = Run();
        while (true)
        {
            try
            {
                if (!iter.MoveNext())
                {
                    File.AppendAllText(Report, "PASS\n");
                    break;
                }
            }
            catch (Exception e)
            {
                File.AppendAllText(Report, e.ToString());
                break;
            }

            yield return iter.Current;
        }

        Debug.Log("Potion checks finished. See " + Path.GetFullPath(Report));
        EditorApplication.ExitPlaymode();
    }

    static void Check(bool value, string label)
    {
        if (!value)
            throw new Exception("FAIL " + label);
        File.AppendAllText(Report, ++total + " " + label + "\n");
    }

    static FieldInfo Field(object o, string key) => o.GetType().GetField(key, BindingFlags.NonPublic | BindingFlags.Instance);
    static T Read<T>(object o, string key) => (T)Field(o, key).GetValue(o);
    static void Set(object o, string key, object v) => Field(o, key).SetValue(o, v);
    static void Connect(string config = Catalog, string snapshot = null)
    {
        Read<GameplayChannel>(conn, "channel")?.Dispose();
        wire = new MemoryStream();
        var channel = new GameplayChannel(wire, wire);
        if (config != null)
        {
            var session = new PotionSession();
            session.Apply(Packet(123, config));
            session.Apply(Packet(124, snapshot ?? Snapshot(1)));
            Set(channel, "<Potions>k__BackingField", session);
        }

        Set(conn, "channel", channel);
        Set(conn, "ready", true);
    }

    static void Feed(ushort type, string data)
    {
        byte[] payload = Encoding.UTF8.GetBytes(data);
        var frame = new MemoryStream();
        using (var bw = new BinaryWriter(frame, Encoding.UTF8, true))
        {
            bw.Write((ushort)(payload.Length + 2));
            bw.Write(type);
            bw.Write(payload);
        }

        frame.Position = 0;
        var packet = new ClientPacketReader(frame).ReadPacketAsync().GetAwaiter().GetResult();
        GameplayChannel.ValidateGameplay(packet, true, GameServerConnection.Potions != null);
        typeof(GameServerConnection).GetMethod("DispatchGameplay", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(conn, new object[] { packet });
    }

    static string Bag(int hp = 5, int mp = 3, int instant = 1, int regen = 2)
    {
        int[] qty =
        {
            hp,
            mp,
            instant,
            regen
        };
        return string.Join(";", Enumerable.Range(0, 4).Where(i => qty[i] > 0).Select(i => $"{801 + i},{ids[i]},{qty[i]},None,False,None,EtcItem,,,,,True,True").Concat(new[] { "805,1001,1,None,False,T1,Sword,12,,,,False,True", "806,2001,9,None,False,None,EtcItem,,,,,True,True" }));
    }

    static InventorySlotUI Slot(int obj) => slots.Single(s => s.Item?.ObjectId == obj);
    static string Badge(Component obj)
    {
        var p = obj.GetComponentInChildren<PotionSlotFeedback>(true);
        if (!p || !p.isActiveAndEnabled)
            return "";
        var t = p.transform.Find("Countdown").GetComponent<TMP_Text>();
        return t.enabled ? t.text : "";
    }

    static ClientPacket Packet(ushort type, string text) => new ClientPacket(type, Encoding.UTF8.GetBytes(text));
    static void Invalid(Action action, string label)
    {
        try
        {
            action();
        }
        catch (Exception e)when (e is InvalidDataException || e is DecoderFallbackException || e is EndOfStreamException)
        {
            Check(true, label);
            return;
        }

        throw new Exception("Accepted " + label);
    }

    sealed class Duplex : MemoryStream
    {
        internal MemoryStream sent = new MemoryStream();
        internal Duplex(params ClientPacket[] packets)
        {
            using (var w = new BinaryWriter(this, Encoding.UTF8, true))
                foreach (var p in packets)
                {
                    w.Write((ushort)(p.Data.Length + 2));
                    w.Write(p.Type);
                    w.Write(p.Data);
                }

            Position = 0;
        }

        public override System.Threading.Tasks.Task WriteAsync(byte[] b, int i, int n, System.Threading.CancellationToken ct) => sent.WriteAsync(b, i, n, ct);
        public override System.Threading.Tasks.Task<int> ReadAsync(byte[] b, int i, int n, System.Threading.CancellationToken ct) => base.ReadAsync(b, i, Math.Min(1, n), ct);
    }

    static void Protocol()
    {
        var ok = new ClientPacket(111, new byte[] { 1, 0 });
        var pose = Packet(115, "1|0|42|1|0|0|0|0");
        var cfg = Packet(123, Catalog);
        var cd = Packet(124, Snapshot(1, 2500));
        void Entry(bool sync, params ClientPacket[] packets)
        {
            var io = new Duplex(packets);
            using var ch = new GameplayChannel(io, io);
            var list = ch.EnterAsync(ch.Reader.ReadPacketAsync(), default, sync).GetAwaiter().GetResult();
            Check(BitConverter.ToString(io.sent.ToArray()) == (sync ? "03-00-7A-00-01-" : "") + "03-00-6E-00-01-03-00-72-00-31", "serialized entry and pose order, sync=" + sync);
            Check(list.Select(p => p.Type).SequenceEqual(new ushort[] { 24, 115 }) && (sync ? ch.Potions.Countdown(2001, cd.ReceivedAt, out _) == 3 : ch.Potions == null), "fragmented entry, staged cooldowns, inventory and pose");
        }

        var bag = Packet(24, Bag());
        Entry(true, cfg, cd, bag, ok, pose);
        Entry(false, bag, ok, pose);
        Invalid(() => Entry(true, cd, cfg, ok, pose), "reversed snapshot");
        Invalid(() => Entry(true, cfg, ok, pose), "missing initial deadlines");
        Invalid(() => Entry(true, cfg, cd, new ClientPacket(111, new byte[] { 1, 2 })), "invalid world response");
        Invalid(() => Entry(false, cfg, cd, ok, pose), "unnegotiated catalog");
        foreach (ushort t in new ushort[]
        {
            115,
            116,
            117,
            120,
            124,
            125,
            24,
            31,
            34
        }

        )
            GameplayChannel.ValidateGameplay(Packet(t, "1"), true, true);
        Check(true, "existing gameplay extensions and synchronized packets");
        foreach (ushort t in new ushort[]
        {
            122,
            123,
            126,
            111,
            109,
            10
        }

        )
            Invalid(() => GameplayChannel.ValidateGameplay(Packet(t, "1"), true, true), "unexpected gameplay " + t);
        Invalid(() => GameplayChannel.ValidateGameplay(cd, true), "unnegotiated 124");
        Invalid(() => new ClientPacketReader(new MemoryStream(new byte[] { 1, 16, 123, 0 })).ReadPacketAsync().GetAwaiter().GetResult(), "oversize frame header");
        Invalid(() => new ClientPacketReader(new MemoryStream(new byte[] { 3, 0, 123, 0 })).ReadPacketAsync().GetAwaiter().GetResult(), "truncated frame");
        Invalid(() => new PotionSession().Apply(new ClientPacket(123, new byte[] { 255 })), "invalid UTF8");
        foreach (string invalid in new[]
        {
            "2|1|0",
            "1|0|65",
            "1|60001|0",
            Catalog + "|",
            Catalog.Replace("2002", "2001"),
            Catalog.Replace("1000|500", "1001|500"),
            Catalog.Replace("2001", "+2001"),
            Catalog.Replace("Health", "H\n"),
            Catalog.Replace("30000|", "30000|abc"),
            Catalog.Replace("500|10000", "499|10000")
        }

        )
            Invalid(() => new PotionSession().Apply(Packet(123, invalid)), "bad catalog");
        var s = new PotionSession();
        s.Apply(cfg);
        foreach (string invalid in new[]
        {
            Snapshot(1, 3001),
            Snapshot(1, 0, 30001),
            Snapshot(1, 0, 0, 1),
            Snapshot(1).Replace("2006", "2005"),
            Snapshot(2)
        }

        )
            Invalid(() => s.Apply(Packet(124, invalid)), "bad cooldown");
        s.Apply(cd);
        Invalid(() => s.Apply(cd), "stale sequence");
        Invalid(() => s.Apply(Packet(125, "1|3|1|803|2005|0|0|0|0")), "sequence gap");
        foreach (string bad in new[]
        {
            "1|2|1|803|2005|8|0|0|0",
            "1|2|1|803|2005|0|15|0|0",
            "1|2|1|803|999|0|0|0|0",
            "1|2|1|803|2005|1|0|0|0",
            "1|2|1|803|2005|0|0|0"
        }

        )
            Invalid(() => s.Apply(Packet(125, bad)), "malformed event");
        Check(s.Countdown(2001, cd.ReceivedAt + 2, out float f) == 1 && Math.Abs(f - 1f / 6) < .001 && s.Countdown(2001, cd.ReceivedAt + 3, out _) == 0, "receipt clock, fill, expiry and atomic rejection");
        for (int reason = 1; reason <= 14; reason++)
        {
            var x = new PotionSession();
            x.Apply(cfg);
            x.Apply(cd);
            int phase = reason switch
            {
                10 => 4,
                12 => 5,
                13 => 7,
                14 => 6,
                _ => 3
            };
            int id = reason == 9 ? 0 : reason == 2 ? 2002 : 2001;
            x.Apply(Packet(125, $"1|2|1|801|{id}|0|0|0|0"));
            x.Apply(Packet(125, $"1|3|1|801|{id}|{phase}|{reason}|0|0"));
            Check(x.Activation == null && x.Uncertain == (reason == 13) && (!x.Uncertain || !x.Reserve(801, 2001)), "terminal reason " + reason);
        }

        var a = new PotionSession();
        a.Apply(Packet(123, Modified));
        a.Apply(cd);
        a.Apply(Packet(125, "1|2|1|803|2005|0|0|0|0"));
        a.Apply(Packet(125, "1|3|1|803|2005|1|0|6000|0"));
        a.Apply(Packet(125, "1|4|2|803|2005|0|0|0|0"));
        a.Apply(Packet(125, "1|5|2|803|2005|3|8|0|0"));
        a.Apply(Packet(124, Snapshot(6)));
        Invalid(() => a.Apply(Packet(125, "1|7|2|803|2005|3|8|0|0")), "stale request");
        Check(a.Activation?.Request == 1, "busy rejection preserves activation");
        a.Apply(Packet(125, "1|7|1|803|2005|2|0|0|17"));
        var snap = Packet(124, Snapshot(8, 3000, 0, 14000, 14000));
        a.Apply(snap);
        foreach (int phase in new[]
        {
            3,
            4,
            5,
            6,
            7
        }

        )
        {
            var concurrent = new PotionSession();
            concurrent.Apply(Packet(123, Modified));
            concurrent.Apply(cd);
            concurrent.Apply(Packet(125, "1|2|1|803|2005|0|0|0|0"));
            concurrent.Apply(Packet(125, "1|3|1|803|2005|1|0|6000|0"));
            int reason = phase switch
            {
                3 => 9,
                4 => 10,
                5 => 12,
                6 => 14,
                _ => 13
            };
            concurrent.Apply(Packet(125, $"1|4|1|803|2005|{phase}|{reason}|0|0"));
            Check(concurrent.Activation == null && concurrent.FormatMessage("Warning") == "Warning", "activation cleared for phase " + phase);
        }

        Check(a.FormatMessage("You used Instant Health Potion and restored 17 HP.") == "Instant Health Potion used." && a.Countdown(2001, snap.ReceivedAt, out var ratio) == 14 && Math.Abs(ratio - .7) < .001, "clamped restore and triggering group scale");
    }

    static PointerEventData Pointer(int count, bool right = false) => new PointerEventData(EventSystem.current)
    {
        button = right ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left,
        clickCount = count,
        position = new Vector2(172, 205)
    };
    static void Click(int obj, int count, bool right = false) => Slot(obj).OnPointerClick(Pointer(count, right));
    static void Expect(int obj)
    {
        var data = wire.ToArray();
        Check(data.Length >= 5 && BitConverter.ToUInt16(data, 0) == data.Length - 2 && BitConverter.ToUInt16(data, 2) == 21 && Encoding.UTF8.GetString(data, 4, data.Length - 4) == obj.ToString(), "one packet 21 for object " + obj);
        wire.SetLength(0);
        wire.Position = 0;
    }

    static IEnumerator Run()
    {
        Check(!conn.IsConnected && Read<GameplayChannel>(conn, "channel") == null && ClientInventory.Items.Count == 0, "disconnected isolated scene");
        Connect();
        LoginManager.Instance.OnLoginSuccessful();
        inv = Object.FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include);
        stats = Object.FindAnyObjectByType<PlayerStatsUI>();
        inv.gameObject.SetActive(true);
        yield return null;
        yield return null;
        slots = inv.GetComponentsInChildren<InventorySlotUI>(true);
        Check(slots.Length == 104, "actual inventory grid");
        Feed(31, "300|1400|111|220");
        Feed(34, "100|800");
        Feed(24, Bag());
        var tip = ItemTooltipUI.Instance;
        Protocol();
        string Tooltip(int obj)
        {
            var slot = Slot(obj);
            inv.ShowItemTooltip(slot.Item, (RectTransform)slot.transform);
            return Read<TMP_Text>(tip, "descriptionText").text;
        }

        IEnumerator Capture(string name)
        {
            if (replay) { yield return null; yield break; }
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(D + name + ".png"), 2);
        }
        int seq = 1;
        for (int i = 0; i < 4; i++)
        {
            int obj = 801 + i;
            var item = Slot(obj);
            Check(inv.ItemVisuals.TryGet(ids[i], out var def) && def.Icon && def.Icon == item.ShortcutIcon, "sprite " + ids[i]);
            string description = Tooltip(obj);
            Check(Read<TMP_Text>(tip, "itemNameText").text == names[i] && Read<TMP_Text>(tip, "itemTypeText").text == "Potion" && description.Contains(new[] { "50 HP every 1s", "150 MP", "300 HP", "25 MP every 1s" }[i]) && description.Contains("3s"), "tooltip " + ids[i]);
            tip.Hide();
            Click(obj, 1);
            Check(wire.Length == 0 && inv.SelectedObjectId == obj, "select " + ids[i]);
            Click(obj, 2);
            Expect(obj);
            Click(obj, 3);
            Click(obj, 1, true);
            Check(wire.Length == 0, "no duplicate use while awaiting receipt");
            Feed(125, $"1|{++seq}|{i + 1}|{obj}|{ids[i]}|0|0|0|0");
            Check(!conn.GetComponent<PotionActivationBar>() && GameServerConnection.Potions.Activation == null, "zero activation");
            Feed(125, $"1|{++seq}|{i + 1}|{obj}|{ids[i]}|3|3|0|0");
            Feed(124, Snapshot(++seq));
        }

        Check(stats.CurrentHp == 300 && stats.CurrentMp == 100 && Slot(803).Item.Quantity == 1, "no local debit or healing");
        Click(801, 1, true);
        Expect(801);
        Feed(125, "1|14|5|801|2001|0|0|0|0");
        Feed(125, "1|15|5|801|2001|2|0|0|0");
        Check(!conn.GetComponent<PotionActivationBar>() && stats.CurrentHp == 300, "no future tick credit");
        Feed(124, Snapshot(16, 2800, 19000));
        Feed(25, "61|You used Health Potion. HP regeneration started.");
        var log = Read<RectTransform>(ChatManager.Instance, "_combatContent");
        Check(log.GetChild(log.childCount-1).GetComponent<TMP_Text>().text == "Health Potion used.", "simple use message");
        var bar = Object.FindAnyObjectByType<SkillShortcutBarUI>();
        bar.SetItem(1, 2001);
        bar.SetItem(2, 2002);
        bar.SetItem(3, 2005);
        var shortcuts = Read<System.Collections.Generic.List<SkillShortcutSlotUI>>(bar, "slots");
        Feed(24, Bag(4));
        Feed(24, Bag(4));
        yield return null;
        yield return null;
        Check(Badge(Slot(801)) != "" && Badge(Slot(801)) == Badge(Slot(806)) && Badge(shortcuts[0]) == Badge(Slot(801)), "duplicate stacks, refresh and shortcut");
        Check(int.Parse(Badge(shortcuts[1])) <= 3 && Badge(shortcuts[1]) == Badge(Slot(802)), "global cooldown");
        Check(Read<TMP_Text>(Slot(801), "quantityText").text == "4", "stack quantity");
        var arc = Slot(801).GetComponentInChildren<PotionSlotFeedback>().transform.Find("Potion status").GetComponent<Image>();
        Check(arc.sprite && arc.enabled && arc.fillMethod == Image.FillMethod.Radial360 && arc.fillAmount > 0 && arc.fillAmount < 1, "radial sprite and partial fill");
        Tooltip(801);
        yield return Capture("cooldowns");
        yield return new WaitForSecondsRealtime(.35f);
        tip.Hide();
        inv.gameObject.SetActive(false);
        inv.gameObject.SetActive(true);
        yield return null;
        Check(Badge(Slot(801)) == Badge(shortcuts[0]) && int.Parse(Badge(shortcuts[0])) <= 19, "reopen preserves timers");
        int oldIndex = Slot(801).SlotIndex;
        inv.MoveItem(801, Slot(805).SlotIndex);
        yield return null;
        Check(Slot(801).SlotIndex != oldIndex && Badge(Slot(801)) == Badge(shortcuts[0]), "move stack");
        bar.SetItem(4, 2001);
        shortcuts[0].ClearShortcut();
        yield return null;
        Check(Badge(shortcuts[3]) == Badge(Slot(801)) && Badge(shortcuts[0]) == "", "move shortcut");
        bar.SetItem(1, 2001);
        shortcuts[3].ClearShortcut();
        Feed(24, Bag(13).Split(";806,")[0]);
        yield return null;
        Check(!slots.Any(s => s.Item?.ObjectId == 806) && Badge(Slot(801)) == Badge(shortcuts[0]), "merged stack");
        Feed(24, Bag(4, 3, 0));
        yield return null;
        Check(Badge(Slot(806)) == Badge(shortcuts[0]), "split stack");
        Check(!slots.Any(s => s.Item?.ObjectId == 803), "last stack removed");
        Feed(24, Bag());
        yield return null;
        Check(slots.Count(s => s.Item != null) == 6 && Badge(shortcuts[2]) == Badge(Slot(803)), "reacquired stack");
        Feed(31, "600|1400|111|220");
        Feed(34, "250|800");
        Check(Read<Slider>(stats, "hpSlider").value == 600 && Read<Slider>(stats, "mpSlider").value == 250 && stats.CurrentCp == 111, "instant HP MP CP snapshots");
        for (int j = 1; j <= 10; j++)
        {
            Feed(31, $"{600 + j * 50}|1400|111|220");
            Feed(34, $"{250 + j * 25}|800");
            Check(Read<TMP_Text>(stats, "hpText").text == $"{600 + j * 50} / 1400" && Read<TMP_Text>(stats, "mpText").text == $"{250 + j * 25} / 800", "gradual HP/MP " + j);
        }

        Click(805, 1);
        Click(805, 2);
        Expect(805);
        var scroll = Slot(801).GetComponentInParent<ScrollRect>();
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = 1;
        var wheel = Pointer(0);
        wheel.scrollDelta = new Vector2(0, -2);
        Slot(801).OnScroll(wheel);
        yield return null;
        Check(scroll.verticalNormalizedPosition < 1, "scroll through potion");
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1;
        var prior = GameServerConnection.Potions;
        Connect(null);
        Feed(24, Bag());
        Check(Tooltip(803) == "Potion details unavailable.", "unnegotiated fallback");
        tip.Hide();
        Connect(Modified, Snapshot(1, 1000, 0, 8000, 12500));
        Feed(24, Bag());
        yield return null;
        var updated = Tooltip(803);
        Check(updated.Contains("500 HP") && updated.Contains("20s") && updated.Contains("5s") && updated.Contains("6s") && updated.Contains("RED"), "server-only catalog change");
        Check(int.Parse(Badge(Slot(801))) <= 8 && int.Parse(Badge(Slot(803))) > 8, "reconnect shared and individual");
        prior.Apply(Packet(125, "1|17|6|801|2001|0|0|0|0"));
        Check(GameServerConnection.Potions.Activation == null && GameServerConnection.Potions.Find(2005).Power == 500, "stale session isolation");
        yield return Capture("tooltip");
        yield return new WaitForSecondsRealtime(.35f);
        tip.Hide();
        Connect(Modified);
        Feed(24, Bag());
        yield return null;
        Check(Badge(Slot(801)) == "" && Badge(shortcuts[0]) == "", "new character or restart, empty timers");
        Feed(24, Bag(4, 3, 0));
        yield return null;
        Check(Badge(shortcuts[2]) == "Empty", "shortcut without item");
        Feed(24, Bag());
        yield return null;
        var actor = Object.FindAnyObjectByType<PlayerInteraction>(FindObjectsInactive.Include);
        typeof(PlayerInteraction).GetMethod("ActivateItemShortcut", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(actor, new object[] { 3, 2005 });
        Expect(803);
        Feed(125, "1|2|1|803|2005|0|0|0|0");
        Feed(125, "1|3|1|803|2005|1|0|6000|0");
        yield return new WaitForSecondsRealtime(2.1f);
        var hud = conn.GetComponent<PotionActivationBar>();
        Check(hud.enabled && Read<Image>(hud, "fill").enabled && Read<Image>(hud, "fill").rectTransform.rect.width > 0, "activation progress");
        yield return Capture("activation");
        yield return new WaitForSecondsRealtime(4.1f);
        Check(Read<TMP_Text>(hud, "caption").text.Contains("Awaiting") && Slot(803).Item.Quantity == 1, "wait for terminal");
        Feed(125, "1|4|1|803|2005|4|10|0|0");
        Feed(124, Snapshot(5));
        Check(!hud.enabled && !Read<Image>(hud, "fill").isActiveAndEnabled && GameServerConnection.Potions.Activation == null, "cancellation");
        Feed(31, "1400|1400|150|220");
        var chat = Read<RectTransform>(ChatManager.Instance, "_combatContent");
        int before = chat.childCount;
        Feed(125, "1|6|2|801|2001|0|0|0|0");
        Feed(125, "1|7|2|801|2001|3|1|0|0");
        Feed(124, Snapshot(8));
        Check(before == chat.childCount, "no chat from events");
        Feed(25, "61|Your HP is already full.");
        var message = chat.GetChild(chat.childCount - 1).GetComponent<TMP_Text>();
        Check(chat.childCount == before + 1 && message.text == "Your HP is already full." && !message.richText, "one plain system message");
        Feed(125, "1|9|3|802|2002|0|0|0|0");
        Feed(125, "1|10|3|802|2002|3|4|0|0");
        Feed(124, Snapshot(11, 1500));
        Feed(25, "61|Potion use is on cooldown.");
        Check(log.GetChild(log.childCount-1).GetComponent<TMP_Text>().text == "Mana Potion is not ready to use." && !hud.enabled, "named cooldown in chat only");
        yield return null;
        yield return Capture("rejection");
        yield return new WaitForSecondsRealtime(.4f);
        Feed(125, "1|12|4|803|2005|0|0|0|0");
        Feed(125, "1|13|4|803|2005|1|0|6000|0");
        var active = Read<GameplayChannel>(conn, "channel");
        typeof(GameServerConnection).GetMethod("EndConnection", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(conn, new object[] { active, "Isolated test" });
        yield return null;
        yield return null;
        Check(GameServerConnection.Potions == null && !hud.enabled && Badge(shortcuts[0]) == "", "disconnect during activation");
    }
}
#endif
