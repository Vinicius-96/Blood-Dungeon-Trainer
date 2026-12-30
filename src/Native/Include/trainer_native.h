// Trainer native core: C ABI used by the managed side (src/Native/Interop).
#pragma once
#include <stdint.h>

#ifdef TRAINER_NATIVE_EXPORTS
#define TRAINER_API extern "C" __declspec(dllexport)
#else
#define TRAINER_API extern "C" __declspec(dllimport)
#endif

typedef enum TrainerStatus : int32_t {
    TRAINER_OK = 0,
    TRAINER_INVALID_ARGUMENT = 1,
    TRAINER_ACCESS_DENIED = 2,
    TRAINER_NOT_SUPPORTED = 3, // expected runtime structures were not found
    TRAINER_NOT_FOUND = 4,     // the variable does not exist right now
    TRAINER_WRONG_TYPE = 5,    // the variable is not numeric
    TRAINER_READ_FAILED = 6,
    TRAINER_WRITE_FAILED = 7
} TrainerStatus;

typedef struct TrainerSession TrainerSession;

TRAINER_API int32_t trainer_abi_version(void);
TRAINER_API TrainerStatus trainer_open(uint32_t pid, TrainerSession** session);
TRAINER_API void trainer_close(TrainerSession* session);
TRAINER_API int32_t trainer_is_alive(TrainerSession* session);
TRAINER_API TrainerStatus trainer_image_identity(TrainerSession* session, uint32_t* time_date_stamp, uint32_t* size_of_image);

// Paths (UTF-8): "global.x", "global.struct.x", "Object.x", "@gamespeed".
// "~Object.x" also reaches the instance last seen when a paused game has put it aside.
TRAINER_API TrainerStatus trainer_read(TrainerSession* session, const char* path, double* value);
TRAINER_API TrainerStatus trainer_write(TrainerSession* session, const char* path, double value);
