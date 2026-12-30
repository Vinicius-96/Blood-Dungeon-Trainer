#include "gamemaker.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstring>

namespace trainer {
namespace {

// Layout of the runtime objects, confirmed in Blood Dungeon 1.0.20.0.
constexpr std::uint64_t kObjectVariables = 0x08; // YYObjectBase -> variable map
constexpr std::uint64_t kInstanceFlags = 0xB0;
constexpr std::uint32_t kInstanceDestroyed = 0x1;
constexpr std::uint32_t kInstanceDeactivated = 0x2;
constexpr std::uint32_t kInstanceUnavailable = kInstanceDestroyed | kInstanceDeactivated;
constexpr std::uint64_t kClassName = 0x00;
constexpr std::uint64_t kClassInstances = 0x68;
constexpr std::uint64_t kTimingFps = 0x18;
constexpr std::uint32_t kFirstVariableId = 100000;
constexpr std::uint32_t kKindMask = 0x00FFFFFF;
constexpr std::uint32_t kKindReal = 0;
constexpr std::uint32_t kKindBool = 13;
constexpr double kMaxFps = 1000;
constexpr std::string_view kGameSpeed = "@gamespeed";

struct RValue { double real; std::uint32_t flags; std::uint32_t kind; };
struct VariableMap { std::int32_t size, used, mask, grow; std::uint64_t elements; };
struct VariableElement { std::uint64_t value; std::int32_t key; std::uint32_t hash; };
struct HashTable { std::uint64_t buckets; std::int32_t mask; std::int32_t count; };
struct Bucket { std::uint64_t first, last; };
struct HashNode { std::uint64_t previous, next; std::int32_t key; std::int32_t pad; std::uint64_t value; };
struct ListNode { std::uint64_t next, previous, value; };
struct InstanceHeader { std::uint32_t flags; std::int32_t id, type; }; // at kInstanceFlags
static_assert(sizeof(RValue) == 16 && sizeof(VariableMap) == 24 && sizeof(VariableElement) == 16);
static_assert(sizeof(HashTable) == 16 && sizeof(Bucket) == 16 && sizeof(HashNode) == 32 && sizeof(ListNode) == 24);

bool valid_fps(double fps) { return fps > 0 && fps <= kMaxFps; }

int hex_digit(char c) { return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10; }

std::vector<int> parse_pattern(std::string_view text) {
    std::vector<int> out;
    for (std::size_t i = 0; i + 1 < text.size(); i += 3)
        out.push_back(text[i] == '?' ? -1 : hex_digit(text[i]) * 16 + hex_digit(text[i + 1]));
    return out;
}

} // namespace

std::uint32_t ModuleImage::u32(std::uint32_t offset) const noexcept {
    std::uint32_t value = 0;
    if (offset + sizeof value <= bytes_.size()) std::memcpy(&value, bytes_.data() + offset, sizeof value);
    return value;
}

std::uint32_t ModuleImage::relative_target(std::uint32_t operand) const noexcept { return operand + 4 + u32(operand); }

std::optional<ModuleImage> ModuleImage::load(const Process& process, std::uint64_t base) {
    ModuleImage image;
    image.base_ = base;
    const auto dos = process.read<IMAGE_DOS_HEADER>(image.base_);
    if (!dos || dos->e_magic != IMAGE_DOS_SIGNATURE || dos->e_lfanew <= 0) return std::nullopt;
    const auto nt_address = image.base_ + static_cast<std::uint32_t>(dos->e_lfanew);
    const auto nt = process.read<IMAGE_NT_HEADERS64>(nt_address);
    if (!nt || nt->Signature != IMAGE_NT_SIGNATURE || nt->FileHeader.Machine != IMAGE_FILE_MACHINE_AMD64) return std::nullopt;
    image.timestamp_ = nt->FileHeader.TimeDateStamp;
    image.bytes_.resize(nt->OptionalHeader.SizeOfImage);

    const auto table = nt_address + offsetof(IMAGE_NT_HEADERS64, OptionalHeader) + nt->FileHeader.SizeOfOptionalHeader;
    for (std::uint32_t i = 0; i < nt->FileHeader.NumberOfSections; ++i) {
        const auto header = process.read<IMAGE_SECTION_HEADER>(table + i * sizeof(IMAGE_SECTION_HEADER));
        if (!header) return std::nullopt;
        const std::string_view name(reinterpret_cast<const char*>(header->Name), strnlen(reinterpret_cast<const char*>(header->Name), 8));
        Section* target = name == ".text" ? &image.text_ : name == ".rdata" ? &image.rdata_ : name == ".data" ? &image.data_ : nullptr;
        if (!target) continue;
        const auto begin = header->VirtualAddress;
        const auto end = std::min<std::uint64_t>(std::uint64_t{begin} + header->Misc.VirtualSize, image.bytes_.size());
        if (begin >= end) return std::nullopt;
        *target = {begin, static_cast<std::uint32_t>(end)};
        if (!process.read(image.base_ + begin, std::as_writable_bytes(std::span(image.bytes_.data() + begin, end - begin)))) return std::nullopt;
    }
    if (!image.text_.end || !image.rdata_.end || !image.data_.end) return std::nullopt;
    return image;
}

std::optional<std::uint32_t> ModuleImage::variable_slot(std::string_view name) const {
    std::string needle(1, '\0');
    needle.append(name).push_back('\0');
    std::vector<std::uint64_t> names;
    const auto end = bytes_.begin() + rdata_.end;
    for (auto it = bytes_.begin() + rdata_.begin; (it = std::search(it, end, needle.begin(), needle.end(),
             [](std::uint8_t a, char b) { return a == static_cast<std::uint8_t>(b); })) != end; ++it)
        names.push_back(base_ + static_cast<std::uint64_t>(it - bytes_.begin()) + 1);

    std::optional<std::uint32_t> slot;
    for (auto offset = (data_.begin + 7) & ~7u; offset + 16 <= data_.end; offset += 8) {
        std::uint64_t pointer;
        std::memcpy(&pointer, bytes_.data() + offset, sizeof pointer);
        if (std::find(names.begin(), names.end(), pointer) == names.end()) continue;
        if (u32(offset + 12) != 0 || u32(offset + 8) < kFirstVariableId || u32(offset + 8) > 2 * kFirstVariableId) continue;
        if (slot && u32(*slot) != u32(offset + 8)) return std::nullopt; // ambiguous
        slot = offset + 8;
    }
    return slot;
}

std::map<std::string, std::uint32_t, std::less<>> ModuleImage::variables() const {
    std::map<std::string, std::uint32_t, std::less<>> found;
    for (auto offset = (data_.begin + 7) & ~7u; offset + 16 <= data_.end; offset += 8) {
        const auto id = u32(offset + 8);
        if (u32(offset + 12) != 0 || id < kFirstVariableId || id > 2 * kFirstVariableId) continue;
        std::uint64_t pointer;
        std::memcpy(&pointer, bytes_.data() + offset, sizeof pointer);
        if (pointer <= base_ + rdata_.begin || pointer >= base_ + rdata_.end) continue;
        const auto start = static_cast<std::size_t>(pointer - base_);
        const auto length = strnlen(reinterpret_cast<const char*>(bytes_.data() + start), rdata_.end - start);
        if (length == 0 || bytes_[start - 1] != 0 || start + length == rdata_.end) continue;
        const auto [item, added] = found.try_emplace(std::string(reinterpret_cast<const char*>(bytes_.data() + start), length), id);
        if (!added && item->second != id) item->second = 0;
    }
    return found;
}

std::optional<std::uint32_t> ModuleImage::pattern_target(std::string_view text, std::uint32_t operand) const {
    const auto pattern = parse_pattern(text);
    std::optional<std::uint32_t> target;
    for (auto i = text_.begin; i + pattern.size() <= text_.end; ++i) {
        if (bytes_[i] != pattern[0]) continue;
        bool match = true;
        for (std::size_t k = 1; match && k < pattern.size(); ++k) match = pattern[k] < 0 || bytes_[i + k] == pattern[k];
        if (!match) continue;
        const auto found = relative_target(i + operand);
        if (found < data_.begin || found >= data_.end || (target && *target != found)) return std::nullopt;
        target = found;
    }
    return target;
}

// mov rcx,[global]; mov rax,[rcx]; mov edx,[slot] - how the game itself reads a global.
std::optional<std::uint32_t> ModuleImage::global_object(std::uint32_t slot) const {
    constexpr std::array<std::uint8_t, 3> load{0x48, 0x8B, 0x0D};
    constexpr std::array<std::uint8_t, 5> use{0x48, 0x8B, 0x01, 0x8B, 0x15};
    std::optional<std::uint32_t> target;
    for (auto i = text_.begin; i + 16 <= text_.end; ++i) {
        if (bytes_[i] != load[0] || std::memcmp(&bytes_[i], load.data(), load.size()) != 0 ||
            std::memcmp(&bytes_[i + 7], use.data(), use.size()) != 0 || relative_target(i + 12) != slot) continue;
        const auto found = relative_target(i + 3);
        if (target && *target != found) return std::nullopt;
        target = found;
    }
    return target;
}

std::optional<GameMaker> GameMaker::attach(const Process& process, const ModuleImage& image) {
    GameMaker game;
    const auto known_global = image.variable_slot("cheating");
    const auto global = known_global ? image.global_object(*known_global) : std::nullopt;
    const auto objects = image.pattern_target(
        "48 89 5C 24 10 48 89 6C 24 18 48 89 74 24 20 41 56 48 83 EC 30 4C 8B 15 ?? ?? ?? ?? 49 8B F1 48 63 D9", 24);
    const auto timing = image.pattern_target("83 F8 01 75 ?? F2 0F 10 0D ?? ?? ?? ?? F2 0F 5E CE 48 8D 0D ?? ?? ?? ?? E8", 20);
    if (!global || !objects || !timing) return std::nullopt;
    game.global_pointer_ = image.base() + *global;
    game.object_table_pointer_ = image.base() + *objects;
    game.timing_ = image.base() + *timing;
    game.variables_ = image.variables();

    double probe = 0;
    if (game.read(process, "global.cheating", probe) != Access::Ok) return std::nullopt;
    return game;
}

std::optional<std::uint32_t> GameMaker::variable_id(std::string_view name) const {
    const auto it = variables_.find(name);
    return it != variables_.end() && it->second != 0 ? std::optional(it->second) : std::nullopt;
}

std::optional<std::uint64_t> GameMaker::member(const Process& process, std::uint64_t object, std::uint32_t id) const {
    const auto map_address = process.read<std::uint64_t>(object + kObjectVariables);
    if (!map_address) return std::nullopt;
    const auto map = process.read<VariableMap>(*map_address);
    if (!map || map->size <= 0 || map->size > (1 << 20) || map->mask != map->size - 1) return std::nullopt;
    const std::uint32_t hash = (id + 1) & 0x7FFFFFFF;
    auto index = static_cast<std::int32_t>(hash) & map->mask;
    for (std::int32_t distance = 0; distance <= map->mask; ++distance, index = (index + 1) & map->mask) {
        const auto element = process.read<VariableElement>(map->elements + static_cast<std::uint64_t>(index) * sizeof(VariableElement));
        if (!element || element->hash == 0) return std::nullopt;
        if (element->hash == hash && static_cast<std::uint32_t>(element->key) == id) return element->value;
        if (((map->size - (static_cast<std::int32_t>(element->hash) & map->mask) + index) & map->mask) < distance) return std::nullopt;
    }
    return std::nullopt;
}

std::optional<std::uint64_t> GameMaker::object_class(const Process& process, std::string_view object_name) {
    const std::string key(object_name);
    if (const auto it = classes_.find(key); it != classes_.end()) return it->second;
    const auto table_address = process.read<std::uint64_t>(object_table_pointer_);
    const auto table = table_address ? process.read<HashTable>(*table_address) : std::nullopt;
    if (!table || table->mask < 0 || table->mask > 0xFFFF || key.size() > 62) return std::nullopt;
    for (std::int32_t i = 0; i <= table->mask; ++i) {
        const auto bucket = process.read<Bucket>(table->buckets + static_cast<std::uint64_t>(i) * sizeof(Bucket));
        auto node_address = bucket ? bucket->first : 0;
        for (int guard = 0; node_address != 0 && guard < 4096; ++guard) {
            const auto node = process.read<HashNode>(node_address);
            if (!node) break;
            const auto name_address = process.read<std::uint64_t>(node->value + kClassName);
            std::array<char, 64> text{};
            if (name_address && process.read(*name_address, std::as_writable_bytes(std::span(text.data(), key.size() + 1))) &&
                std::memcmp(text.data(), key.c_str(), key.size() + 1) == 0)
                return classes_.emplace(key, node->value).first->second;
            node_address = node->next;
        }
    }
    return std::nullopt;
}

std::optional<std::uint64_t> GameMaker::instance(const Process& process, std::string_view object_name, bool or_paused) {
    const auto type = object_class(process, object_name);
    auto node_address = type ? process.read<std::uint64_t>(*type + kClassInstances).value_or(0) : 0;
    for (int guard = 0; node_address != 0 && guard < 4096; ++guard) {
        const auto node = process.read<ListNode>(node_address);
        if (!node) break;
        const auto header = process.read<InstanceHeader>(node->value + kInstanceFlags);
        if (header && (header->flags & kInstanceUnavailable) == 0) {
            auto& seen = last_seen_[std::string(object_name)];
            if (seen.address != node->value || seen.id != header->id || seen.type != header->type)
                seen = {node->value, process.read<std::uint64_t>(node->value).value_or(0), header->id, header->type};
            return node->value;
        }
        node_address = node->next;
    }
    return or_paused ? paused_instance(process, object_name) : std::nullopt;
}

// A paused game takes instances out of the list, so only one seen before can be found. It has to
// be the very same one, still whole: put aside, not destroyed, and with its own class and id.
std::optional<std::uint64_t> GameMaker::paused_instance(const Process& process, std::string_view object_name) const {
    const auto it = last_seen_.find(std::string(object_name));
    if (it == last_seen_.end()) return std::nullopt;
    const auto& seen = it->second;
    const auto header = process.read<InstanceHeader>(seen.address + kInstanceFlags);
    if (!header || (header->flags & kInstanceUnavailable) != kInstanceDeactivated || header->id != seen.id || header->type != seen.type ||
        process.read<std::uint64_t>(seen.address) != seen.vtable) return std::nullopt;
    return seen.address;
}

GameMaker::Location GameMaker::locate(const Process& process, std::string_view path) {
    if (path == kGameSpeed) {
        const auto fps = process.read<double>(timing_ + kTimingFps);
        if (!fps) return {Access::ReadFailed};
        if (!valid_fps(*fps)) return {Access::NotFound};
        return {Access::Ok, timing_ + kTimingFps, *fps};
    }

    const bool or_paused = path.starts_with('~');
    if (or_paused) path.remove_prefix(1);
    const auto first = path.find('.');
    if (first == std::string_view::npos) return {Access::NotFound};
    const auto root = path.substr(0, first);
    auto rest = path.substr(first + 1);
    auto owner = root == "global" ? process.read<std::uint64_t>(global_pointer_) : instance(process, root, or_paused);

    while (owner && *owner) {
        const auto dot = rest.find('.');
        const auto id = variable_id(rest.substr(0, dot));
        const auto address = id ? member(process, *owner, *id) : std::nullopt;
        if (!address) return {Access::NotFound};
        const auto value = process.read<RValue>(*address);
        if (!value) return {Access::ReadFailed};
        const auto kind = value->kind & kKindMask;
        if (dot == std::string_view::npos) {
            if (kind != kKindReal && kind != kKindBool) return {Access::WrongType};
            return {Access::Ok, *address, value->real};
        }
        if (kind != 6) return {Access::WrongType}; // struct
        std::uint64_t object;
        std::memcpy(&object, &value->real, sizeof object);
        owner = object;
        rest = rest.substr(dot + 1);
    }
    return {Access::NotFound};
}

Access GameMaker::read(const Process& process, std::string_view path, double& value) {
    const auto location = locate(process, path);
    if (location.status == Access::Ok) value = location.value;
    return location.status;
}

Access GameMaker::write(const Process& process, std::string_view path, double value) {
    if (path == kGameSpeed && !valid_fps(value)) return Access::WriteFailed; // it could not be read back or undone
    const auto location = locate(process, path);
    if (location.status != Access::Ok) return location.status;
    return process.write(location.address, value) ? Access::Ok : Access::WriteFailed;
}

} // namespace trainer
