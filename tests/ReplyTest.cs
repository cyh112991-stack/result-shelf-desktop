using System;
class ReplyTest {
    static int Main(){
        var answer=Local.Parse(new[]{
            "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\",\"turn_id\":\"a\",\"last_agent_message\":\"中文\\n正文\"},\"timestamp\":\"2026-01-01T09:00:00Z\"}",
            "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\",\"turn_id\":\"x\",\"root_turn_id\":\"y\",\"last_agent_message\":\"nested\"}}",
            "{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_started\"}}"
        });
        if(answer.Text!="中文\n正文"||answer.Turn!="a")return 1;
        if(ResultThreads.Title("项目周报 · 初版")!="项目周报")return 2;
        if(ResultThreads.Title("工具 1.2")!="工具 1.2")return 3;
        try{Local.Valid("../bad");return 4;}catch{}
        try{Local.Parse(new string[0]);return 5;}catch{}
        Console.WriteLine("PASS: completed reply, subturn exclusion, names, missing reply.");
        return 0;
    }
}
