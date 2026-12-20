#include "StageDetector.h"
#include "SlotManager.h"
#include "PipeManager.h"
#include "Logger.h"

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// StageDetector
//
// Creates a detector with no probes.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
StageDetector::StageDetector()
    : _lastDetectMs(0)
{
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// ClearProbes
//
// Removes the probes of one session and forgets the stage last reported for it, which stops
// detection for that session.  Other sessions are not affected.
//
// sessionName:  The session whose probes are removed
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void StageDetector::ClearProbes(const std::string& sessionName)
{
    size_t removed = _probesBySession.erase(sessionName);
    _reportedStages.erase(sessionName);
    Logger::Instance().Write("StageDetector::ClearProbes: session=%s, probe lists removed=%u.",
        sessionName.c_str(), (unsigned int)removed);
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// AddProbe
//
// Adds one probe to the probe list of one session.  A session with at least one probe is watched.
//
// sessionName:  The session the probe is for
// probe:        The probe to add
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void StageDetector::AddProbe(const std::string& sessionName, const StageProbe& probe)
{
    std::vector<StageProbe>& probes = _probesBySession[sessionName];
    probes.push_back(probe);
    Logger::Instance().Write("StageDetector::AddProbe: session=%s stage=%u anchor=%u x=%d y=%d color=(%u,%u,%u) tolerance=%u. %u probes held for the session.",
        sessionName.c_str(), probe.stage, probe.anchor, probe.x, probe.y,
        (unsigned int)probe.red, (unsigned int)probe.green, (unsigned int)probe.blue, (unsigned int)probe.tolerance,
        (unsigned int)probes.size());
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// Detect
//
// Recognizes the login stage of every assigned slot whose session has probes, at most once per
// detection interval.  Each session is tested with its own probes against its own frame.  Probe
// offsets are measured on the client area of the window, which sits inside the captured frame
// below the title bar and inside the borders.  A login_stage message is sent to Glass for each
// session whose stage differs from the last one reported.  A session whose frame cannot be
// sampled is reported as StageNone.
//
// slotManager:  The slots whose captured frames are tested
// pipeManager:  The pipe the login_stage messages are sent on
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
void StageDetector::Detect(SlotManager& slotManager, PipeManager& pipeManager)
{
    if (_probesBySession.empty())
    {
        return;
    }

    ULONGLONG now = GetTickCount64();
    if ((now - _lastDetectMs) < DetectIntervalMs)
    {
        return;
    }
    _lastDetectMs = now;

    std::lock_guard<std::mutex> lock(slotManager.GetMutex());
    const std::multimap<SlotID, std::unique_ptr<SlotInfo>>& slots = slotManager.GetSlots();

    for (const std::pair<const SlotID, std::unique_ptr<SlotInfo>>& pair : slots)
    {
        SlotInfo* slot = pair.second.get();
        if (slot->hwnd == NULL)
        {
            continue;
        }

        std::map<std::string, std::vector<StageProbe>>::const_iterator sessionProbes =
            _probesBySession.find(slot->sessionName);
        if (sessionProbes == _probesBySession.end())
        {
            continue;
        }
        const std::vector<StageProbe>& probes = sessionProbes->second;

        int frameWidth = slot->capture.GetWidth();
        int frameHeight = slot->capture.GetHeight();

        // The client area inside the frame: side borders are taken as equal, the bottom border
        // as the same thickness, and the remaining height above the client area as the title bar.
        int clientWidth = frameWidth;
        int clientHeight = frameHeight;
        RECT clientRect = {};
        if (GetClientRect(slot->hwnd, &clientRect))
        {
            clientWidth = clientRect.right - clientRect.left;
            clientHeight = clientRect.bottom - clientRect.top;
        }
        int clientLeft = (frameWidth - clientWidth) / 2;
        int clientTop = frameHeight - clientHeight - clientLeft;

        std::vector<POINT> points;
        points.reserve(probes.size());
        for (const StageProbe& probe : probes)
        {
            POINT point = {};
            point.x = clientLeft + probe.x;
            point.y = clientTop + probe.y;
            if (probe.anchor == AnchorFrameCenter)
            {
                point.x += clientWidth / 2;
                point.y += clientHeight / 2;
            }
            points.push_back(point);
        }

        unsigned int stage = StageNone;
        std::vector<uint32_t> colors;
        if (slot->capture.SamplePixels(points, colors))
        {
            stage = MatchStage(probes, colors);
        }

        std::map<std::string, unsigned int>::iterator reported = _reportedStages.find(slot->sessionName);
        if ((reported != _reportedStages.end()) && (reported->second == stage))
        {
            continue;
        }

        _reportedStages[slot->sessionName] = stage;
        pipeManager.Send("login_stage " + slot->sessionName + " " + std::to_string(stage));
        Logger::Instance().Write("StageDetector::Detect: session=%s stage=%u frame=%dx%d client=%dx%d at (%d,%d)",
            slot->sessionName.c_str(), stage, frameWidth, frameHeight, clientWidth, clientHeight, clientLeft, clientTop);
    }
}

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// MatchStage
//
// Finds the login stage shown by a set of sampled colors.  A stage matches when every one of its
// probes is within tolerance of its expected color in all three channels.
//
// probes:  The probes that were sampled
// colors:  One color per probe, in the same order, as 0xAARRGGBB
//
// Returns the lowest numbered stage that matches, or StageNone when no stage matches.
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
unsigned int StageDetector::MatchStage(const std::vector<StageProbe>& probes, const std::vector<uint32_t>& colors) const
{
    std::map<unsigned int, bool> stageMatches;

    for (size_t index = 0; index < probes.size(); index++)
    {
        const StageProbe& probe = probes[index];
        uint32_t color = colors[index];
        int red = (int)((color >> 16) & 0xFF);
        int green = (int)((color >> 8) & 0xFF);
        int blue = (int)(color & 0xFF);
        int tolerance = (int)probe.tolerance;

        bool matches =
            (red >= (int)probe.red - tolerance) && (red <= (int)probe.red + tolerance) &&
            (green >= (int)probe.green - tolerance) && (green <= (int)probe.green + tolerance) &&
            (blue >= (int)probe.blue - tolerance) && (blue <= (int)probe.blue + tolerance);

        std::map<unsigned int, bool>::iterator found = stageMatches.find(probe.stage);
        if (found == stageMatches.end())
        {
            stageMatches[probe.stage] = matches;
        }
        else if (!matches)
        {
            found->second = false;
        }
    }

    for (const std::pair<const unsigned int, bool>& entry : stageMatches)
    {
        if (entry.second)
        {
            return entry.first;
        }
    }

    return StageNone;
}