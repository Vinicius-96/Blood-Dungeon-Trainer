#include "trainer_native.h"

#include <cmath>
#include <memory>
#include <mutex>
#include <new>

#include "gamemaker.h"

#include <tlhelp32.h>

struct TrainerSession {
    std::mutex gate;
    trainer::Process process;
    std::uint32_t timestamp = 0, size = 0;
    std::optional<trainer::GameMaker> game;
};

namespace {

TrainerStatus to_status(trainer::Access access) {
    switch (access) {
        case trainer::Access::Ok: return TRAINER_OK;
        case trainer::Access::NotFound: return TRAINER_NOT_FOUND;
        case trainer::Access::WrongType: return TRAINER_WRONG_TYPE;
        case trainer::Access::ReadFailed: return TRAINER_READ_FAILED;
        case trainer::Access::WriteFailed: return TRAINER_WRITE_FAILED;
    }
    return TRAINER_NOT_FOUND;
}

std::uint64_t main_module(std::uint32_t pid) {
    const trainer::UniqueHandle snapshot(CreateToolhelp32Snapshot(TH32CS_SNAPMODULE, pid));
    MODULEENTRY32W entry{.dwSize = sizeof(MODULEENTRY32W)};
    return snapshot && Module32FirstW(snapshot.get(), &entry) ? reinterpret_cast<std::uint64_t>(entry.modBaseAddr) : 0;
}

// No C++ exception may cross the C boundary.
template <class F> TrainerStatus guarded(F&& action) noexcept {
    try { return action(); }
    catch (...) { return TRAINER_READ_FAILED; }
}

} // namespace

int32_t trainer_abi_version(void) { return 1; }

TrainerStatus trainer_open(uint32_t pid, TrainerSession** result) {
    if (!result) return TRAINER_INVALID_ARGUMENT;
    *result = nullptr;
    return guarded([&] {
        auto session = std::make_unique<TrainerSession>();
        if (!session->process.open(pid)) return GetLastError() == ERROR_ACCESS_DENIED ? TRAINER_ACCESS_DENIED : TRAINER_NOT_FOUND;
        const auto image = trainer::ModuleImage::load(session->process, main_module(pid));
        if (!image) return TRAINER_NOT_SUPPORTED;
        session->timestamp = image->timestamp();
        session->size = image->size();
        session->game = trainer::GameMaker::attach(session->process, *image);
        if (!session->game) return TRAINER_NOT_SUPPORTED;
        *result = session.release();
        return TRAINER_OK;
    });
}

void trainer_close(TrainerSession* session) { delete session; }

int32_t trainer_is_alive(TrainerSession* session) { return session && session->process.alive() ? 1 : 0; }

TrainerStatus trainer_image_identity(TrainerSession* session, uint32_t* time_date_stamp, uint32_t* size_of_image) {
    if (!session || !time_date_stamp || !size_of_image) return TRAINER_INVALID_ARGUMENT;
    *time_date_stamp = session->timestamp;
    *size_of_image = session->size;
    return TRAINER_OK;
}

TrainerStatus trainer_read(TrainerSession* session, const char* path, double* value) {
    if (!session || !path || !value) return TRAINER_INVALID_ARGUMENT;
    *value = 0;
    return guarded([&] {
        const std::scoped_lock lock(session->gate);
        return to_status(session->game->read(session->process, path, *value));
    });
}

TrainerStatus trainer_write(TrainerSession* session, const char* path, double value) {
    if (!session || !path || !std::isfinite(value)) return TRAINER_INVALID_ARGUMENT;
    return guarded([&] {
        const std::scoped_lock lock(session->gate);
        return to_status(session->game->write(session->process, path, value));
    });
}
