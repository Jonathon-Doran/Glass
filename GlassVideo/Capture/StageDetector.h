#pragma once

#include <windows.h>
#include <cstdint>
#include <map>
#include <string>
#include <vector>

class SlotManager;
class PipeManager;

//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
// StageProbe
//
// One pixel test used to recognize a login stage.
//
// stage:      The login stage number the probe belongs to
// anchor:     0 when x and y are measured from the center of the frame, 1 from its top-left corner
// x:          Pixels right of the anchor
// y:          Pixels below the anchor
// red:        Expected red value
// green:      Expected green value
// blue:       Expected blue value
// tolerance:  Largest difference allowed in any one channel
//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////
struct StageProbe
{
    unsigned int stage;
    unsigned int anchor;
    int          x;
    int          y;
    uint8_t      red;
    uint8_t      green;
    uint8_t      blue;
    uint8_t      tolerance;
};

class StageDetector
{
public:
    StageDetector();

    void ClearProbes(const std::string& sessionName);
    void AddProbe(const std::string& sessionName, const StageProbe& probe);
    void Detect(SlotManager& slotManager, PipeManager& pipeManager);

private:
    static const ULONGLONG    DetectIntervalMs = 250;       // shortest time between detection passes, in milliseconds
    static const unsigned int AnchorFrameCenter = 0;
    static const unsigned int AnchorTopLeft = 1;
    static const unsigned int StageNone = 0;                // reported when no stage matches

    unsigned int MatchStage(const std::vector<StageProbe>& probes, const std::vector<uint32_t>& colors) const;

    std::map<std::string, std::vector<StageProbe>> _probesBySession;    // the probes of each session being watched
    std::map<std::string, unsigned int>            _reportedStages;     // last stage sent to Glass, by session name
    ULONGLONG                                      _lastDetectMs;       // tick count of the last detection pass
};