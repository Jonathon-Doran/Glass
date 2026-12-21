#pragma once
#include <map>
#include <vector>
#include <set>
#include <string>
#include <mutex>
#include <thread>
#include <atomic>
#include <queue>
#include <memory>       // for unique_ptr
#include <condition_variable>
#include <functional>
#include <windows.h>

typedef unsigned int CommandID;
typedef unsigned int GroupID;
typedef unsigned int StepID;
typedef unsigned int CharacterID;
typedef std::set<std::string> MemberSet;

// Special target group IDs reserved by the Glass protocol.
// Values >= 4 are relay group IDs defined by the database.
enum class SpecialTarget : GroupID
{
    None = 0,
    Self = 1,
    All = 2,
    Others = 3
};

// Describes the type of action a command performs.
enum class CommandActionType
{
    Keystroke,       // press
    KeystrokeHold,   // hold
    KeystrokeRelease, // release
    Text
};

// A single step within a command.
struct CommandStep
{
    StepID              sequence;
    CommandActionType   actionType;
    unsigned int        delayMs;
    std::string         value;
};

// A command definition — maps a command ID to an ordered map of steps.
struct CommandDefinition
{
    CommandID                        id;
    std::map<StepID, CommandStep>    steps;
};

// Tracks repeat state for a running auto-repeat binding.
struct RepeatState
{
    CommandID         commandId;
    GroupID           groupId;
    unsigned int      intervalMs;
    std::thread       thread;
    std::atomic<bool> running;

    RepeatState() : commandId(0), groupId(0), intervalMs(0), running(false) {}
};

// The execution queue and worker thread for one session.  Tasks queued here run in order
// on this session's own thread, so one session's waits never hold up another session.
struct SessionExecutor
{
    std::queue<std::function<void()>>   queue;
    std::mutex                          mutex;
    std::condition_variable             cv;
    std::atomic<bool>                   running;
    std::thread                         thread;

    SessionExecutor() : running(false) {}
};

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// KeyManager
//
// Owns group membership, command definitions, round-robin state, auto-repeat
// threads, and the per-session execution queues for the ISXGlass keyboard system.
//
// Each session has its own queue and worker thread, so sessions execute in
// parallel.  Every Inner Space command passes through one mutex, so commands are
// never passed to Inner Space concurrently.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
class KeyManager
{
public:
    // Starts the execution worker thread.
    void Start();

    // Stops the execution worker thread and all repeat threads cleanly.
    void Shutdown();

    // Clears state in preparation for a new profile.
    void Reset();

    // Stores pending group membership from a bulk relay_group message.
    void LoadRelayGroup(GroupID groupId, const std::vector<CharacterID>& characterIds);

    // Resolves pending group memberships for the given character ID.
    void ResolvePending(CharacterID characterId, const std::string& sessionName);

    // Registers a group ID.
    void DefineGroup(GroupID groupId);

    // Adds a session to a group.
    void AddToGroup(GroupID groupId, const std::string& sessionName);

    // Removes a session from a group (for example due to ATG window)
    void RemoveFromGroup(GroupID groupId, const std::string& sessionName);

    // Removes a session from all groups (for example, due to session disconnect)
    void RemoveFromAllGroups(const std::string& sessionName);

    // Stops a session's executor and its thread, discarding anything still queued.
    void StopExecutor(const std::string& sessionName);

    // Declares a command ID, clearing any existing steps.
    void DeclareCommand(CommandID commandId);

    // Adds or replaces a single step in an existing command definition.
    void AddCommandStep(CommandID commandId, StepID sequence, CommandActionType actionType, unsigned int delayMs, const std::string& value);

    // Executes a command on the given target group via the execution queue.
    void ExecuteCommand(CommandID commandId, GroupID groupId, bool roundRobin);

    // Starts auto-repeat for a command on a group at the given interval.
    void StartRepeat(CommandID commandId, GroupID groupId, unsigned int intervalMs, bool roundRobin);

    // Stops auto-repeat for a command on a group.
    void StopRepeat(CommandID commandId, GroupID groupId);

    // Queues one Inner Space command on a session's executor.
    void EnqueueISCommand(const std::string& sessionName, const std::string& command);

    // The base delay after each typed character, in milliseconds, used when none is given.
    static constexpr unsigned int DefaultTypingDelayBaseMs = 100;

    // Types text into a session, one character at a time, on the session's executor.
    void TypeText(const std::string& sessionName, const std::string& text,
        unsigned int delayBaseMs = DefaultTypingDelayBaseMs);

private:
    std::string SubstituteVariables(const std::string& value);

    // Returns the next session name in round-robin order for the given group.
    std::string RoundRobinNext(GroupID groupId);

    // Enqueues all steps of a command for execution on the given session.
    void EnqueueExecution(const CommandDefinition& cmd, const SessionEntry* session);

    // Session worker thread entry point: drains one session's execution queue.
    void SessionWorker(SessionExecutor* executor, std::string sessionName);

    // Returns the session's executor, creating it and starting its thread on first use.
    SessionExecutor* GetExecutor(const std::string& sessionName);

    // Stops every session's executor and its thread.
    void StopAllExecutors();

    // Returns a randomized human-like delay scaled around the given base value in milliseconds.
    unsigned int HumanDelay(unsigned int baseMs);

    // Passes a command to Inner Space while holding the Inner Space command mutex.
    void RunISCommand(const char* command);

    std::mutex                                           _mutex;
    std::map<GroupID, MemberSet>                         _presentMembers;
    std::map<GroupID, std::set<CharacterID>>             _registeredMembers;
    std::map<GroupID, MemberSet::iterator>               _roundRobinIterators;
    std::map<CommandID, CommandDefinition>               _commands;
    std::map<std::pair<CommandID, GroupID>, RepeatState> _repeats;
   
    // Set when an executor is running; executors are created only while set
    std::atomic<bool>                   _execRunning;

    // Per-session execution
    std::map<std::string, std::unique_ptr<SessionExecutor>> _executors;     // indexed by session name, e.g. "is7"
    std::mutex                          _executorsMutex;     // guards _executors
    std::mutex                          _isCommandMutex;     // held only around pISInterface->ExecuteCommand
};

extern KeyManager g_KeyManager;