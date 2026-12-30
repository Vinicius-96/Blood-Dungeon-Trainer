// Named-variable access for GameMaker (YYC) games. Everything is located by name or by a
// unique code pattern at run time, so no address is hard-coded.
#pragma once
#include <cstddef>
#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

#include "process.h"

namespace trainer {

enum class Access { Ok, NotFound, WrongType, ReadFailed, WriteFailed };

// Snapshot of a loaded module, used only to locate symbols; it can be dropped after GameMaker::attach.
class ModuleImage {
public:
    struct Section { std::uint32_t begin = 0, end = 0; };

    static std::optional<ModuleImage> load(const Process& process, std::uint64_t base);

    std::uint64_t base() const noexcept { return base_; }
    std::uint32_t timestamp() const noexcept { return timestamp_; }
    std::uint32_t size() const noexcept { return static_cast<std::uint32_t>(bytes_.size()); }

    // Offset of the variable id slot in the runtime's {name, id} table.
    std::optional<std::uint32_t> variable_slot(std::string_view name) const;
    // Every variable name with its id; 0 where the same name has more than one.
    std::map<std::string, std::uint32_t, std::less<>> variables() const;
    std::uint32_t u32(std::uint32_t offset) const noexcept;

    // Target of the rip-relative operand at `operand` in every match; nullopt unless all agree.
    std::optional<std::uint32_t> pattern_target(std::string_view pattern, std::uint32_t operand) const;
    std::optional<std::uint32_t> global_object(std::uint32_t slot) const;

private:
    std::uint32_t relative_target(std::uint32_t operand) const noexcept;

    std::uint64_t base_ = 0;
    std::uint32_t timestamp_ = 0;
    std::vector<std::uint8_t> bytes_;
    Section text_, rdata_, data_;
};

class GameMaker {
public:
    static std::optional<GameMaker> attach(const Process& process, const ModuleImage& image);

    Access read(const Process& process, std::string_view path, double& value);
    Access write(const Process& process, std::string_view path, double value);

private:
    struct Location { Access status = Access::NotFound; std::uint64_t address = 0; double value = 0; };

    struct SeenInstance { std::uint64_t address = 0, vtable = 0; std::int32_t id = 0, type = 0; };

    GameMaker() = default;
    Location locate(const Process& process, std::string_view path);
    std::optional<std::uint32_t> variable_id(std::string_view name) const;
    std::optional<std::uint64_t> member(const Process& process, std::uint64_t object, std::uint32_t id) const;
    std::optional<std::uint64_t> instance(const Process& process, std::string_view object_name, bool or_paused);
    std::optional<std::uint64_t> paused_instance(const Process& process, std::string_view object_name) const;
    std::optional<std::uint64_t> object_class(const Process& process, std::string_view object_name);

    std::uint64_t global_pointer_ = 0;
    std::uint64_t object_table_pointer_ = 0;
    std::uint64_t timing_ = 0;
    std::map<std::string, std::uint32_t, std::less<>> variables_;
    std::unordered_map<std::string, std::uint64_t> classes_;
    std::unordered_map<std::string, SeenInstance> last_seen_;
};

} // namespace trainer
