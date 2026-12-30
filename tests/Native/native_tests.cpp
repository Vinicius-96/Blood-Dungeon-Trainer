// The native core runs against a small fake GameMaker runtime laid out in this process's own
// memory: PE headers, {name, id} table, code patterns, objects and hash maps.
#include <gtest/gtest.h>

#include <cstring>
#include <deque>
#include <limits>
#include <string>
#include <vector>

#include "gamemaker.h"
#include "trainer_native.h"

using trainer::Access;

namespace {

constexpr std::uint32_t kReal = 0, kString = 1, kStruct = 6, kBool = 13;

struct Value { double real = 0; std::uint32_t flags = 0, kind = kReal; };
struct Element { Value* value = nullptr; std::int32_t key = 0; std::uint32_t hash = 0; };

// Object with the runtime's robin-hood variable map.
struct Object {
    struct Map { std::int32_t size = 8, used = 0, mask = 7, grow = 6; Element* elements = nullptr; };
    std::uint64_t vtable = 0;
    Map* map_pointer = &map;
    std::byte unknown[0xA0]{};
    std::uint32_t flags = 0; // +0xB0
    std::int32_t instance_id = 0, type = 0;
    Map map;
    Element elements[8];

    Object() { map.elements = elements; }
    Object(const Object&) = delete;
    void set(std::uint32_t id, Value* value) {
        Element item{value, static_cast<std::int32_t>(id), id + 1};
        for (std::uint32_t i = item.hash & 7, distance = 0;; i = (i + 1) & 7, ++distance) {
            if (elements[i].hash == 0) { elements[i] = item; ++map.used; return; }
            const auto other = (i - (elements[i].hash & 7)) & 7;
            if (other < distance) { std::swap(elements[i], item); distance = other; }
        }
    }
};
static_assert(offsetof(Object, map_pointer) == 0x08 && offsetof(Object, flags) == 0xB0);

struct FakeGame {
    static constexpr std::uint32_t kText = 0x1000, kRdata = 0x2000, kData = 0x3000, kSize = 0x5000;
    static constexpr std::uint32_t kGlobal = kData, kObjects = kData + 8, kTiming = kData + 0x10, kNames = kData + 0x100;

    struct Node { std::uint64_t previous = 0; Node* next = nullptr; std::int32_t key = 0, pad = 0; void* value = nullptr; };
    struct Bucket { Node *first = nullptr, *last = nullptr; };
    struct ListNode { ListNode *next = nullptr, *previous = nullptr; Object* value = nullptr; };
    struct Class { const char* name; std::byte unknown[0x60]; ListNode* first; };
    static_assert(offsetof(Class, first) == 0x68);

    std::vector<std::uint64_t> storage = std::vector<std::uint64_t>(kSize / 8);
    Object global, stats, destroyed, keeper;
    std::deque<Value> values;
    ListNode live{nullptr, nullptr, &keeper}, dead{&live, nullptr, &destroyed};
    Class other{"Player", {}, nullptr}, type{"ScoreKeeper", {}, &dead};
    Node other_node{0, nullptr, 541, 0, &other}, type_node{0, nullptr, 605, 0, &type};
    Bucket buckets[2]{{&type_node, &type_node}, {&other_node, &other_node}};
    struct { Bucket* buckets; std::int32_t mask, count; } table{buckets, 1, 2};
    std::uint32_t names = 0, text = kRdata + 1, code = kText;
    trainer::Process process;

    FakeGame() {
        IMAGE_DOS_HEADER dos{};
        dos.e_magic = IMAGE_DOS_SIGNATURE;
        dos.e_lfanew = 0x80;
        put(0, dos);
        IMAGE_NT_HEADERS64 nt{};
        nt.Signature = IMAGE_NT_SIGNATURE;
        nt.FileHeader = {.Machine = IMAGE_FILE_MACHINE_AMD64, .NumberOfSections = 3, .TimeDateStamp = 0x1234,
                         .SizeOfOptionalHeader = sizeof(IMAGE_OPTIONAL_HEADER64)};
        nt.OptionalHeader.SizeOfImage = kSize;
        put(0x80, nt);
        section(0, ".text", kText, 0x1000);
        section(1, ".rdata", kRdata, 0x1000);
        section(2, ".data", kData, 0x2000);

        // cheating and dmg share a hash bucket, which exercises probing.
        name("cheating", 100000); name("cached_stats", 100001); name("dmg", 100008);
        name("title", 100002); name("hits", 100003); name("godMode", 100004); name("unset", 100005);
        global.set(100000, value(0));
        global.set(100008, value(7));
        global.set(100001, reference(&stats));
        global.set(100002, value(0, kString));
        stats.set(100008, value(1.075));
        destroyed.flags = 1;
        destroyed.set(100003, value(99));
        keeper.instance_id = 119328;
        keeper.type = 605;
        keeper.set(100003, value(3));
        keeper.set(100004, value(0, kBool));

        put(kGlobal, &global);
        put(kObjects, &table);
        put(kTiming + 0x18, 60.0);
        global_pattern(kGlobal);
        pattern({0x48, 0x89, 0x5C, 0x24, 0x10, 0x48, 0x89, 0x6C, 0x24, 0x18, 0x48, 0x89, 0x74, 0x24, 0x20, 0x41, 0x56, 0x48,
                 0x83, 0xEC, 0x30, 0x4C, 0x8B, 0x15, 0, 0, 0, 0, 0x49, 0x8B, 0xF1, 0x48, 0x63, 0xD9}, 24, kObjects);
        pattern({0x83, 0xF8, 0x01, 0x75, 0x22, 0xF2, 0x0F, 0x10, 0x0D, 0, 0, 0, 0, 0xF2, 0x0F, 0x5E, 0xCE, 0x48, 0x8D, 0x0D,
                 0, 0, 0, 0, 0xE8}, 20, kTiming);
        EXPECT_TRUE(process.open(GetCurrentProcessId()));
    }

    std::uint8_t* bytes() { return reinterpret_cast<std::uint8_t*>(storage.data()); }
    std::uint64_t base() { return reinterpret_cast<std::uint64_t>(storage.data()); }
    template <class T> void put(std::uint32_t offset, const T& item) { std::memcpy(bytes() + offset, &item, sizeof item); }

    void section(std::uint32_t index, const char* label, std::uint32_t begin, std::uint32_t size) {
        IMAGE_SECTION_HEADER header{};
        std::memcpy(header.Name, label, std::strlen(label));
        header.VirtualAddress = begin;
        header.Misc.VirtualSize = size;
        put(static_cast<std::uint32_t>(0x80 + sizeof(IMAGE_NT_HEADERS64) + index * sizeof header), header);
    }
    void name(const char* label, std::uint32_t id) {
        std::memcpy(bytes() + text, label, std::strlen(label));
        put(kNames + names * 16, base() + text);
        put(kNames + names * 16 + 8, static_cast<std::uint64_t>(id));
        text += static_cast<std::uint32_t>(std::strlen(label)) + 1;
        ++names;
    }
    void pattern(std::vector<std::uint8_t> code_bytes, std::uint32_t operand, std::uint32_t target) {
        std::memcpy(bytes() + code, code_bytes.data(), code_bytes.size());
        put(code + operand, target - (code + operand + 4));
        code += 64;
    }
    // mov rcx,[target]; mov rax,[rcx]; mov edx,[slot of "cheating"]
    void global_pattern(std::uint32_t target) {
        const auto start = code;
        pattern({0x48, 0x8B, 0x0D, 0, 0, 0, 0, 0x48, 0x8B, 0x01, 0x8B, 0x15, 0, 0, 0, 0}, 3, target);
        put(start + 12, kNames + 8 - (start + 16));
    }
    Value* value(double real, std::uint32_t kind = kReal) { return &values.emplace_back(Value{real, 0, kind}); }
    Value* reference(Object* object) {
        auto* item = value(0, kStruct);
        std::memcpy(&item->real, &object, sizeof object);
        return item;
    }
};

class GameMakerTest : public ::testing::Test {
protected:
    FakeGame fake;
    std::optional<trainer::ModuleImage> image;
    std::optional<trainer::GameMaker> game;

    bool attach() {
        image = trainer::ModuleImage::load(fake.process, fake.base());
        if (image) game = trainer::GameMaker::attach(fake.process, *image);
        return game.has_value();
    }
    double read(const char* path) {
        double value = std::numeric_limits<double>::quiet_NaN();
        EXPECT_EQ(game->read(fake.process, path, value), Access::Ok) << path;
        return value;
    }
    Access status(const char* path) { double value; return game->read(fake.process, path, value); }
};

TEST_F(GameMakerTest, ReadsEveryKindOfPath) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(image->timestamp(), 0x1234u);
    EXPECT_EQ(image->size(), FakeGame::kSize);
    EXPECT_EQ(read("global.cheating"), 0);
    EXPECT_EQ(read("global.dmg"), 7);
    EXPECT_EQ(read("global.cached_stats.dmg"), 1.075);
    EXPECT_EQ(read("ScoreKeeper.godMode"), 0);
    EXPECT_EQ(read("@gamespeed"), 60);
}

TEST_F(GameMakerTest, NeedsNoCopyOfTheModuleAfterAttaching) {
    ASSERT_TRUE(attach());
    image.reset();
    EXPECT_EQ(read("global.dmg"), 7);
    EXPECT_EQ(read("ScoreKeeper.hits"), 3);
}

TEST_F(GameMakerTest, RefusesOnlyTheNameThatIsAmbiguous) {
    fake.name("dmg", 100050);
    ASSERT_TRUE(attach());
    EXPECT_EQ(status("global.dmg"), Access::NotFound);
    EXPECT_EQ(read("ScoreKeeper.hits"), 3);
}

TEST_F(GameMakerTest, SkipsDestroyedInstances) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(read("ScoreKeeper.hits"), 3);
    fake.keeper.flags = 2; // deactivated
    EXPECT_EQ(status("ScoreKeeper.hits"), Access::NotFound);
}

TEST_F(GameMakerTest, WritesOnlyTheRequestedValue) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(game->write(fake.process, "global.cached_stats.dmg", 5), Access::Ok);
    EXPECT_EQ(game->write(fake.process, "ScoreKeeper.godMode", 1), Access::Ok);
    EXPECT_EQ(read("global.cached_stats.dmg"), 5);
    EXPECT_EQ(read("ScoreKeeper.godMode"), 1);
    EXPECT_EQ(read("global.dmg"), 7);
    EXPECT_EQ(read("global.cheating"), 0);
    EXPECT_EQ(fake.values[5].kind, kReal);
}

// A paused game takes its instances out of the list but keeps them whole.
TEST_F(GameMakerTest, ReachesAPausedInstanceOnlyWhenAsked) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(read("~ScoreKeeper.hits"), 3);
    fake.dead.next = nullptr;
    fake.keeper.flags = 2;
    EXPECT_EQ(status("ScoreKeeper.hits"), Access::NotFound);
    EXPECT_EQ(read("~ScoreKeeper.hits"), 3);
    EXPECT_EQ(game->write(fake.process, "~ScoreKeeper.hits", 1), Access::Ok);
    EXPECT_EQ(read("~ScoreKeeper.hits"), 1);
    fake.dead.next = &fake.live;
    fake.keeper.flags = 0;
    EXPECT_EQ(read("ScoreKeeper.hits"), 1);
}

TEST_F(GameMakerTest, NeverTouchesAnInstanceThatIsGone) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(status("~Player.hits"), Access::NotFound); // never seen
    EXPECT_EQ(read("ScoreKeeper.hits"), 3);
    fake.dead.next = nullptr;
    const auto refused = [&] { return game->write(fake.process, "~ScoreKeeper.hits", 1) == Access::NotFound; };
    fake.keeper.flags = 0; // out of the list without being put aside
    EXPECT_TRUE(refused());
    fake.keeper.flags = 3; // destroyed
    EXPECT_TRUE(refused());
    fake.keeper.flags = 2;
    fake.keeper.instance_id = 119329; // the memory belongs to another one now
    EXPECT_TRUE(refused());
    fake.keeper.instance_id = 119328;
    fake.keeper.vtable = 1;
    EXPECT_TRUE(refused());
    fake.keeper.vtable = 0;
    EXPECT_FALSE(refused());
}

// A speed the reader refuses could never be put back.
TEST_F(GameMakerTest, NeverWritesASpeedItCannotReadBack) {
    ASSERT_TRUE(attach());
    for (const double speed : {0.0, -60.0, 1000.5, 1440.0}) {
        EXPECT_EQ(game->write(fake.process, "@gamespeed", speed), Access::WriteFailed) << speed;
        ASSERT_EQ(status("@gamespeed"), Access::Ok) << speed;
        EXPECT_EQ(read("@gamespeed"), 60);
    }
    EXPECT_EQ(game->write(fake.process, "@gamespeed", 1000), Access::Ok);
    EXPECT_EQ(read("@gamespeed"), 1000);
}

TEST_F(GameMakerTest, FollowsMovedStructs) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(read("global.cached_stats.dmg"), 1.075);
    Object replacement;
    replacement.set(100008, fake.value(2));
    Object* pointer = &replacement;
    std::memcpy(&fake.values[2].real, &pointer, sizeof pointer);
    EXPECT_EQ(read("global.cached_stats.dmg"), 2);
}

TEST_F(GameMakerTest, RefusesWhatItCannotUse) {
    ASSERT_TRUE(attach());
    EXPECT_EQ(status("global.title"), Access::WrongType);
    EXPECT_EQ(status("global.cached_stats"), Access::WrongType);
    EXPECT_EQ(status("global.dmg.x"), Access::WrongType);
    EXPECT_EQ(status("global.unset"), Access::NotFound);
    EXPECT_EQ(status("global.never_named"), Access::NotFound);
    EXPECT_EQ(status("Player.hits"), Access::NotFound);
    EXPECT_EQ(status("Nobody.hits"), Access::NotFound);
    for (const char* path : {"", ".", "global", "global.", "global..dmg"}) EXPECT_EQ(status(path), Access::NotFound) << path;
    EXPECT_EQ(game->write(fake.process, "global.title", 1), Access::WrongType);
    fake.put(FakeGame::kTiming + 0x18, std::numeric_limits<double>::quiet_NaN());
    EXPECT_EQ(game->write(fake.process, "@gamespeed", 120), Access::NotFound);
}

TEST_F(GameMakerTest, SurvivesDamagedStructures) {
    ASSERT_TRUE(attach());
    fake.global.map.mask = 6;
    EXPECT_EQ(status("global.dmg"), Access::NotFound);
    fake.global.map_pointer = reinterpret_cast<Object::Map*>(0x10);
    EXPECT_EQ(status("global.dmg"), Access::NotFound);
    fake.live.next = &fake.dead; // endless instance list
    fake.keeper.flags = 1;
    EXPECT_EQ(status("ScoreKeeper.hits"), Access::NotFound);
}

TEST_F(GameMakerTest, RefusesAmbiguousPatterns) {
    fake.global_pattern(FakeGame::kObjects);
    EXPECT_FALSE(attach());
}

TEST_F(GameMakerTest, RefusesAmbiguousNames) {
    fake.name("cheating", 100050);
    EXPECT_FALSE(attach());
}

TEST_F(GameMakerTest, RefusesMissingCode) {
    std::memset(fake.bytes() + FakeGame::kText, 0, 0x1000);
    EXPECT_FALSE(attach());
}

TEST_F(GameMakerTest, RefusesBrokenHeaders) {
    fake.put(0, std::uint16_t{0});
    EXPECT_FALSE(attach());
    EXPECT_FALSE(trainer::ModuleImage::load(fake.process, 0));
}

// These go through the real DLL.
TEST(Abi, ReportsItsVersion) { EXPECT_EQ(trainer_abi_version(), 1); }

TEST(Abi, RefusesOtherProgramsAndMissingProcesses) {
    TrainerSession* session = nullptr;
    EXPECT_EQ(trainer_open(GetCurrentProcessId(), &session), TRAINER_NOT_SUPPORTED);
    EXPECT_EQ(session, nullptr);
    EXPECT_NE(trainer_open(0xFFFFFFF0, &session), TRAINER_OK);
    EXPECT_EQ(session, nullptr);
}

TEST(Abi, ChecksArguments) {
    double value = 0;
    std::uint32_t number = 0;
    EXPECT_EQ(trainer_open(1, nullptr), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_read(nullptr, "global.x", &value), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_write(nullptr, "global.x", 1), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_image_identity(nullptr, &number, &number), TRAINER_INVALID_ARGUMENT);
    EXPECT_EQ(trainer_is_alive(nullptr), 0);
    trainer_close(nullptr);
}

} // namespace
