#pragma once
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>

#include <cstdint>
#include <optional>
#include <span>
#include <type_traits>
#include <utility>

namespace trainer {

class UniqueHandle {
public:
    UniqueHandle() = default;
    explicit UniqueHandle(HANDLE h) noexcept : handle_(h == INVALID_HANDLE_VALUE ? nullptr : h) {}
    UniqueHandle(UniqueHandle&& other) noexcept : handle_(std::exchange(other.handle_, nullptr)) {}
    UniqueHandle& operator=(UniqueHandle&& other) noexcept {
        if (this != &other) { reset(); handle_ = std::exchange(other.handle_, nullptr); }
        return *this;
    }
    ~UniqueHandle() { reset(); }
    explicit operator bool() const noexcept { return handle_ != nullptr; }
    HANDLE get() const noexcept { return handle_; }

private:
    void reset() noexcept { if (handle_) CloseHandle(std::exchange(handle_, nullptr)); }
    HANDLE handle_ = nullptr;
};

// Data access to one process. No code is injected and no thread is created in it.
class Process {
public:
    static constexpr DWORD kAccess = PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_VM_READ | PROCESS_VM_WRITE |
                                     PROCESS_VM_OPERATION | SYNCHRONIZE;

    bool open(std::uint32_t pid) noexcept {
        handle_ = UniqueHandle(OpenProcess(kAccess, FALSE, pid));
        return static_cast<bool>(handle_);
    }

    bool alive() const noexcept { return WaitForSingleObject(handle_.get(), 0) == WAIT_TIMEOUT; }

    bool read(std::uint64_t address, std::span<std::byte> out) const noexcept {
        SIZE_T done = 0;
        return address != 0 &&
               ReadProcessMemory(handle_.get(), reinterpret_cast<LPCVOID>(address), out.data(), out.size(), &done) &&
               done == out.size();
    }

    template <class T>
        requires std::is_trivially_copyable_v<T>
    std::optional<T> read(std::uint64_t address) const noexcept {
        T value{};
        if (!read(address, std::as_writable_bytes(std::span(&value, 1)))) return std::nullopt;
        return value;
    }

    // Only aligned doubles are ever written, which x64 stores atomically.
    bool write(std::uint64_t address, double value) const noexcept {
        SIZE_T done = 0;
        return address != 0 && address % alignof(double) == 0 &&
               WriteProcessMemory(handle_.get(), reinterpret_cast<LPVOID>(address), &value, sizeof value, &done) &&
               done == sizeof value;
    }

private:
    UniqueHandle handle_;
};

} // namespace trainer
