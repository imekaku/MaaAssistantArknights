#include "StageNavigationTask.h"

#include <boost/regex.hpp>
#include <optional>
#include <ranges>

#include "Config/TaskData.h"
#include "Task/ProcessTask.h"
#include "Task/StageNavigationHelper.h"
#include "Utils/Logger.hpp"

namespace
{
enum class ChapterDifficultyMode
{
    Unsupported,
    PreStageNormalHard,
    PostStageNormalHard,
};

std::optional<int> parse_chapter_number(const std::string& chapter)
{
    try {
        return std::stoi(chapter);
    }
    catch (...) {
        return std::nullopt;
    }
}

ChapterDifficultyMode get_chapter_difficulty_mode(int chapter_num)
{
    if (chapter_num >= 10 && chapter_num <= 14) {
        return ChapterDifficultyMode::PreStageNormalHard;
    }
    if (chapter_num >= 15) {
        return ChapterDifficultyMode::PostStageNormalHard;
    }
    return ChapterDifficultyMode::Unsupported;
}
}

bool asst::StageNavigationTask::set_stage_name(const std::string& stage_name, bool exact)
{
    LogTraceFunction;

    clear();
    m_exact = exact;

    // 已有关卡优先使用 tasks.json 中的逻辑
    if (Task.get(stage_name)) {
        m_is_directly = true;
        // CE/LS 默认会在第五、六关之间自动选择；指定关卡代理时只允许进入输入的关卡。
        const bool select_level =
            stage_name == "CE-5" || stage_name == "CE-6" || stage_name == "LS-5" || stage_name == "LS-6";
        m_directly_task = exact && select_level ? "Exact-" + stage_name : stage_name;
        m_stage_code = stage_name;
        Log.info("directly task", m_directly_task);
        return true;
    }
    m_is_directly = false;

    static const boost::regex stage_regex(R"(^([A-Za-z]{0,3})(\d{1,2})-(\d{1,2})(?:-?(\w+))*$)");
    static const boost::regex exact_stage_regex(R"(^([A-Za-z]{0,3})(\d{1,2})-(\d{1,2})(?:-(\w+))?$)");
    boost::smatch stage_sm;
    if (!boost::regex_match(stage_name, stage_sm, exact ? exact_stage_regex : stage_regex)) {
        Log.error("The stage name is not in invalid, or is not main line stage", stage_name);
        return false;
    }

    // 10-1 -> [1] "", [2] "10", [3] "1", [4] ""
    // JT8-2 -> [1] "JT", [2] "8", [3] "2", [4] ""
    // H10-1-Hard -> [1] "H", [2] "10", [3] "1", [4] "Hard"
    const std::string& stage_prefix = stage_sm[1].str();
    const std::string& chapter = stage_sm[2].str();
    const std::string& stage_index = stage_sm[3].str();
    const std::string& difficulty = stage_sm[4].str();

    static const std::string episode_task_prefix = "Episode";
    m_chapter_task = episode_task_prefix + chapter;
    Log.info("chapter task", m_chapter_task);
    if (!Task.get(m_chapter_task)) {
        Log.error("chapter task not exists", m_chapter_task);
        return false;
    }

    if (!difficulty.empty()) {
        std::string upper_difficulty = difficulty;
        upper_difficulty[0] = static_cast<char>(::toupper(upper_difficulty[0]));
        for (size_t i = 1; i < upper_difficulty.size(); ++i) {
            upper_difficulty[i] = static_cast<char>(::tolower(upper_difficulty[i]));
        }

        const auto chapter_num = parse_chapter_number(chapter);
        if (!chapter_num.has_value()) {
            Log.error("chapter is invalid", chapter);
            return false;
        }

        const auto mode = get_chapter_difficulty_mode(*chapter_num);
        m_switch_difficulty_after_stage_selection = mode == ChapterDifficultyMode::PostStageNormalHard;
        if (mode == ChapterDifficultyMode::PreStageNormalHard) {
            if (upper_difficulty != "Hard" && upper_difficulty != "Normal") {
                Log.error("only Normal/Hard is supported for chapter 10-14", upper_difficulty);
                return false;
            }
            static const std::string difficulty_task_prefix = "ChapterDifficulty";
            m_difficulty_tasks = { difficulty_task_prefix + upper_difficulty };
        }
        else if (mode == ChapterDifficultyMode::PostStageNormalHard) {
            if (upper_difficulty == "Hard") {
                m_difficulty_tasks = { "ChangeToRaidDifficulty", "RaidConfirm" };
            }
            else if (upper_difficulty == "Normal") {
                m_difficulty_tasks = { "ChangeToNormalDifficulty", "NormalConfirm" };
            }
            else {
                Log.error("only Normal/Hard is supported for chapter 15+", upper_difficulty);
                return false;
            }
        }
        else {
            Log.error("difficulty suffix is not supported in this chapter", chapter, upper_difficulty);
            return false;
        }

        for (const auto& difficulty_task : m_difficulty_tasks) {
            Log.info("difficulty task", difficulty_task);
            if (!Task.get(difficulty_task)) {
                Log.error("difficulty task not exists", difficulty_task);
                return false;
            }
        }
    }

    std::string upper_prefix = stage_prefix;
    std::ranges::transform(upper_prefix, upper_prefix.begin(), [](const char ch) -> char {
        return static_cast<char>(::toupper(ch));
    });
    m_stage_code = upper_prefix + chapter + "-" + stage_index;
    Log.info("stage code", m_stage_code);

    return true;
}

bool asst::StageNavigationTask::set_current_map_stage(const std::string& stage_code)
{
    // 只接受地图上显示的编号，不把输入当作任务名或章节导航指令。
    static const boost::regex code_regex(R"(^[A-Za-z0-9]+(?:-[A-Za-z0-9]+)*-[A-Za-z]*[0-9]+$)");
    if (!boost::regex_match(stage_code, code_regex)) {
        LogError << __FUNCTION__ << "Invalid map stage code" << stage_code;
        return false;
    }

    clear();
    m_current_map_only = true;
    m_stage_code = stage_code;
    std::ranges::transform(m_stage_code, m_stage_code.begin(), [](unsigned char ch) {
        return static_cast<char>(std::toupper(ch));
    });
    return true;
}

bool asst::StageNavigationTask::find_on_current_map()
{
    LogInfo << __FUNCTION__ << "Searching current map for" << m_stage_code;
    const auto prefix = m_stage_code + "@";
    const auto verified = prefix + "AutoDeployMapVerified";
    auto click = Task.get<OcrTaskInfo>(prefix + "AutoDeployMapClick");
    auto check = Task.get<OcrTaskInfo>(verified);
    if (!click || !check) {
        return false;
    }
    click->text = { m_stage_code };
    check->text = { m_stage_code };

    // 滑动超限、掉线等路径也可以正常结束 ProcessTask。只有详情页核对成功才允许开战。
    ProcessTask search(*this, { prefix + "AutoDeployMapBegin" });
    search.set_retry_times(5);
    return search.run() && !need_exit() && search.get_last_task_name() == verified;
}

bool asst::StageNavigationTask::_run()
{
    if (m_current_map_only) {
        return find_on_current_map();
    }
    if (!navigate()) {
        return false;
    }
    if (!m_exact) {
        return true;
    }

    // 部分导航流程在找不到关卡时也会正常返回。开战前核对关卡详情页，避免误打其他关卡。
    const auto check = m_stage_code + "@ClickedCorrectStage";
    auto ocr = Task.get<OcrTaskInfo>(check);
    if (!ocr) {
        return false;
    }
    auto compact = m_stage_code;
    utils::string_replace_all_in_place(compact, { { "-", "" } });
    ocr->text = { m_stage_code, compact };
    return ProcessTask(*this, { check, "Fight@OfflineConfirm" }).set_retry_times(5).run();
}

bool asst::StageNavigationTask::navigate()
{
    LogTraceFunction;

    // 上一次作战与目标关一致时直接点击进入（资源关等复刷收益明显）；
    // 内部标识与显示代号不一致的关卡（剿灭 "Annihilation"、SSReopen 的 "-OpenOpt" 后缀等）
    // fullMatch 永不命中，自然回退直接导航
    if (try_last_battle()) {
        return true;
    }

    if (m_is_directly) {
        ProcessTask task(*this, { m_directly_task });
        task.set_retry_times(RetryTimesDefault);
        bool ret = task.run();
        if (!ret && task.get_last_task_name().empty() && m_directly_task.ends_with(AnnihilationSuffix)) {
            // 待办清单里找不到剿灭入口，视为本周已完成而跳过；但也可能是识别失败，需让用户知道跳过了
            LogInfo << __FUNCTION__ << "| annihilation entry not found, skip fight";
            callback(AsstMsg::SubTaskExtraInfo, basic_info_with_what("AnnihilationEntryNotFound"));
            m_fight_task_ptr->set_enable(false);
            return true;
        }
        else if (ret && task.get_last_task_name().ends_with("Annihilation@UnableToAgent2")) {
            return false;
        }
        else {
            return ret;
        }
    }

    return chapter_wayfinding() && swipe_and_find_stage() && switch_difficulty_after_stage_selection();
}

bool asst::StageNavigationTask::try_last_battle()
{
    LogTraceFunction;

    if (m_last_battle_checked) {
        return false;
    }
    m_last_battle_checked = true;

    if (m_stage_code.empty()) {
        return false;
    }

    // 关卡代号不含难度且快路径不执行难度切换，指定了难度的导航必须走完整流程
    if (!m_difficulty_tasks.empty()) {
        return false;
    }

    Task.get<OcrTaskInfo>("LastBattleStageName")->text = { m_stage_code };
    Log.info("Try last battle shortcut for", m_stage_code);
    // 快路径需要快速失败以回退到完整导航，不用默认重试次数
    return ProcessTask(*this, { "LastBattleStageName" }).set_retry_times(3).run();
}

void asst::StageNavigationTask::clear() noexcept
{
    m_current_map_only = false;
    m_exact = false;
    m_is_directly = false;
    m_directly_task.clear();
    m_chapter_task.clear();
    m_difficulty_tasks.clear();
    m_stage_code.clear();
    m_switch_difficulty_after_stage_selection = false;
    m_last_battle_checked = false;
}

bool asst::StageNavigationTask::chapter_wayfinding()
{
    LogTraceFunction;

    if (!ProcessTask(*this, { m_chapter_task }).set_retry_times(RetryTimesDefault).run()) {
        return false;
    }

    if (!m_difficulty_tasks.empty() && !m_switch_difficulty_after_stage_selection) {
        return ProcessTask(*this, m_difficulty_tasks).set_retry_times(RetryTimesDefault).run();
    }

    return true;
}

bool asst::StageNavigationTask::swipe_and_find_stage()
{
    LogTraceFunction;

    // 优先检查是否存在对应活动关卡名的模板资源，如果存在则走模板匹配
    std::string templ_path = StageNavigationHelper::get_stage_template_path(m_stage_code);
    if (!templ_path.empty()) {
        Log.info("Stage template found, using template matching for", m_stage_code, ", templ:", templ_path);
        Task.get<MatchTaskInfo>(m_stage_code + "@ClickStageByTemplate")->templ_names = { templ_path + ".png" };
        Task.get<OcrTaskInfo>(m_stage_code + "@ClickedCorrectStageByTemplateOrSwipe")->text = { m_stage_code };
        return ProcessTask(*this, { m_stage_code + "@StageNavigationByTemplateMatchBegin" })
            .set_retry_times(RetryTimesDefault)
            .run();
    }

    // 无模板，使用 OCR 匹配
    Task.get<OcrTaskInfo>(m_stage_code + "@ClickStageName")->text = { m_stage_code };
    std::string replace_m_stage_code = m_stage_code;
    utils::string_replace_all_in_place(replace_m_stage_code, { { "-", "" } });
    Task.get<OcrTaskInfo>(m_stage_code + "@ClickedCorrectStage")->text = { m_stage_code, replace_m_stage_code };

    return ProcessTask(*this, { m_stage_code + "@ClickStageName", m_stage_code + "@StageNavigationBegin" })
        .set_retry_times(RetryTimesDefault)
        .run();
}

bool asst::StageNavigationTask::switch_difficulty_after_stage_selection()
{
    LogTraceFunction;

    if (m_difficulty_tasks.empty() || !m_switch_difficulty_after_stage_selection) {
        return true;
    }

    return ProcessTask(*this, m_difficulty_tasks).set_retry_times(RetryTimesDefault).run();
}
