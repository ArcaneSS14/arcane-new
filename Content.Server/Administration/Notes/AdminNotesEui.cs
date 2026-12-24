using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.Administration.Notes;
using Content.Shared.Database;
using Content.Shared.Eui;
using System.Linq;
using System.Threading.Tasks;
using Robust.Shared.Network;
using static Content.Shared.Administration.Notes.AdminNoteEuiMsg;
using Content.Server.Database; // Arcane

namespace Content.Server.Administration.Notes;

public sealed partial class AdminNotesEui : BaseEui
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminNotesManager _notesMan = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IServerDbManager _db = default!; // Arcane

    public AdminNotesEui()
    {
        IoCManager.InjectDependencies(this);
    }

    private NetUserId NotedPlayer { get; set; }
    private string NotedPlayerName { get; set; } = string.Empty;
    private bool HasConnectedBefore { get; set; }
    private Dictionary<(int, NoteType), SharedAdminNote> Notes { get; set; } = new();
    // Arcane-Start
    private readonly HashSet<(int Id, NoteType Type)> _dirtyPunishmentNotes = new();
    private Task _initialNotesLoad = Task.CompletedTask;
    private uint _noteSelection;
    private bool _readingPunishmentNotes;
    // Arcane-End

    public override async void Opened()
    {
        base.Opened();

        _admins.OnPermsChanged += OnPermsChanged;
        _notesMan.NoteAdded += NoteModified;
        _notesMan.NoteModified += NoteModified;
        _notesMan.NoteDeleted += NoteDeleted;
    }

    public override void Closed()
    {
        base.Closed();
        ResetPunishmentNoteReads(); // Arcane

        _admins.OnPermsChanged -= OnPermsChanged;
        _notesMan.NoteAdded -= NoteModified;
        _notesMan.NoteModified -= NoteModified;
        _notesMan.NoteDeleted -= NoteDeleted;
    }

    public override EuiStateBase GetNewState()
    {
        return new AdminNotesEuiState(
            NotedPlayerName,
            Notes,
            _notesMan.CanCreate(Player), // Trauma - removed HasConnectedBefore check it doesn't work in debug?
            _notesMan.CanDelete(Player),
            _notesMan.CanEdit(Player),
            _notesMan.CanWatchlist(Player) // Trauma
        );
    }

    public override async void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        switch (msg)
        {
            case CreateNoteRequest request:
                {
                    if (!_notesMan.CanCreate(Player) || request.NoteType is not (NoteType.Note or NoteType.Watchlist or NoteType.Message)) // Arcane-Edit: Permission > Permission and valid creatable type
                    {
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(request.Message))
                    {
                        break;
                    }

                    // Arcane-Start
                    if (request.NoteType == NoteType.Note && (request.NoteSeverity is not { } severity || !Enum.IsDefined(severity)))
                        break;
                    // Arcane-End

                    if (request.ExpiryTime is not null && request.ExpiryTime <= DateTime.UtcNow)
                    {
                        break;
                    }

                    await _notesMan.AddAdminRemark(Player, NotedPlayer, request.NoteType, request.Message, request.NoteSeverity, request.Secret, request.ExpiryTime);
                    break;
                }
            case DeleteNoteRequest request:
                {
                    if (!_notesMan.CanDelete(Player) || !Notes.ContainsKey((request.Id, request.Type))) // Arcane-Edit: Permission > Permission and selected note
                    {
                        break;
                    }

                    await _notesMan.DeleteAdminRemark(request.Id, request.Type, Player);
                    break;
                }
            case EditNoteRequest request:
                {
                    if (!_notesMan.CanEdit(Player) || !Notes.ContainsKey((request.Id, request.Type))) // Arcane-Edit: Permission > Permission and selected note
                    {
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(request.Message))
                    {
                        break;
                    }

                    // Arcane-Start
                    if (request.Type is not (NoteType.Message or NoteType.Watchlist) &&
                        (request.NoteSeverity is not { } severity || !Enum.IsDefined(severity)))
                        break;
                    // Arcane-End
                    await _notesMan.ModifyAdminRemark(request.Id, request.Type, Player, request.Message, request.NoteSeverity, request.Secret, request.ExpiryTime);
                    break;
                }
        }
    }

    public async Task ChangeNotedPlayer(NetUserId notedPlayer)
    {
        NotedPlayer = notedPlayer;
        // Arcane-Start
        Notes.Clear();
        ResetPunishmentNoteReads();
        // Arcane-End
        await (_initialNotesLoad = LoadFromDb()); // Arcane-Edit: Standalone load > Order later view reads after initial state
    }

    private void NoteModified(SharedAdminNote note)
    {
        if (!note.Players.Contains(NotedPlayer))
            return;

        // Arcane-Start
        if (QueuePunishmentNoteRead(note))
            return;
        // Arcane-End
        Notes[(note.Id, note.NoteType)] = note;
        StateDirty();
    }

    private void NoteDeleted(SharedAdminNote note)
    {
        if (!note.Players.Contains(NotedPlayer))
            return;

        // Arcane-Start
        if (_readingPunishmentNotes || !_initialNotesLoad.IsCompleted)
            QueuePunishmentNoteRead(note);
        // Arcane-End
        Notes.Remove((note.Id, note.NoteType));
        StateDirty();
    }

    // Arcane-Start
    private void ResetPunishmentNoteReads()
    {
        _noteSelection++;
        _dirtyPunishmentNotes.Clear();
        _readingPunishmentNotes = false;
        _initialNotesLoad = Task.CompletedTask;
    }

    private bool QueuePunishmentNoteRead(SharedAdminNote note)
    {
        if (note.NoteType is not (NoteType.DClassBan or NoteType.PacifismBan or NoteType.HardPacifismBan))
            return false;

        _dirtyPunishmentNotes.Add((note.Id, note.NoteType));
        if (!_readingPunishmentNotes)
            _ = ReadPunishmentNotes(_noteSelection);
        return true;
    }

    // Only the open view reads the latest stored rows. Repeat edits to a row need at most one
    // pending read, and moderator writes and gameplay restrictions never wait for the UI.
    private async Task ReadPunishmentNotes(uint selection)
    {
        bool Current() => !IsShutDown && selection == _noteSelection && _notesMan.CanView(Player);
        _readingPunishmentNotes = true;
        try
        {
            await _initialNotesLoad;
            while (Current() && _dirtyPunishmentNotes.Count > 0)
            {
                var key = _dirtyPunishmentNotes.First();
                _dirtyPunishmentNotes.Remove(key);
                try
                {
                    var stored = await _db.GetBanAsNoteAsync(key.Id);
                    if (!Current())
                        return;
                    if (_dirtyPunishmentNotes.Contains(key))
                        continue;

                    var current = stored is { Deleted: false } && stored.Players.Any(p => p.UserId == NotedPlayer)
                        ? stored.ToShared()
                        : null;
                    if (current != null && current.NoteType == key.Type)
                        Notes[key] = current;
                    else if (!Notes.Remove(key))
                        continue;
                    StateDirty();
                }
                catch (Exception e)
                {
                    Logger.GetSawmill("admin.notes").Warning($"Unable to refresh punishment note #{key.Id} in the open view: {e}");
                }
            }
        }
        catch (Exception e)
        {
            Logger.GetSawmill("admin.notes").Warning($"Unable to load the open notes view: {e}");
        }
        finally
        {
            if (selection == _noteSelection)
            {
                _readingPunishmentNotes = false;
                _dirtyPunishmentNotes.Clear();
            }
        }
    }
    // Arcane-End

    private async Task LoadFromDb()
    {
        // Arcane-Edit-Start
        var selected = NotedPlayer;
        var selection = _noteSelection;
        var locatedPlayer = await _locator.LookupIdAsync(selected);
        var remarks = await _notesMan.GetAllAdminRemarks(selected);
        if (IsShutDown || selection != _noteSelection || !_notesMan.CanView(Player))
            return;
        // Arcane-Edit-End
        NotedPlayerName = locatedPlayer?.Username ?? string.Empty;
        HasConnectedBefore = locatedPlayer?.LastAddress is not null;
        Notes = (from note in remarks // Arcane-Edit: Inline lookup > Verified selection snapshot
                 select note.ToShared())
            .ToDictionary(sharedNote => (sharedNote.Id, sharedNote.NoteType));
        StateDirty();
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player != Player)
        {
            return;
        }

        if (!_notesMan.CanView(Player))
        {
            Close();
        }
        else
        {
            StateDirty();
        }
    }
}
