"""Optional interoperability test with the Python MCP SDK. Uses test-only stdio."""
import asyncio
import importlib.metadata
import json
import sys
import tomllib

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client


async def main():
    config = tomllib.loads(sys.stdin.buffer.read().decode("utf-8-sig"))["mcp_servers"]["otoroom"]
    server = StdioServerParameters(**config)
    async with stdio_client(server) as (reader, writer):
        async with ClientSession(reader, writer) as session:
            hello = await session.initialize()
            assert hello.serverInfo.name == "OtoRoom"
            tools = (await session.list_tools()).tools
            names = {tool.name for tool in tools}
            assert len(names) == len(tools) and len(names) >= 24
            assert {"otoroom_state", "otoroom_file", "otoroom_command", "otoroom_song"} <= names

            async def run(name, args=None):
                response = await session.call_tool("otoroom_" + name, args or {})
                assert not response.isError and response.structuredContent
                assert json.loads(response.content[0].text) == response.structuredContent
                return response.structuredContent

            state = await run("state")
            assert state["bpm"] == 136 and state["tracks"][0]["name"] == "作曲テスト"
            assert state["write"] and state["files"]
            await run("track", dict(action="edit", track=0, pan=34))
            assert (await run("state"))["tracks"][0]["pan"] == 34
            await run("command", dict(id="undo"))
            assert (await run("state"))["tracks"][0]["pan"] == -72
            result = await run("catalog", dict(type="sounds", query="ピアノ"))
            assert any(item["name"] == "グランドピアノ" for item in result["entries"])
            await run("window", dict(action="show", id="utau"))
            print("MCP", importlib.metadata.version("mcp"), hello.protocolVersion, len(tools), "tools, TOML, Unicode, edit, undo")


if __name__ == "__main__":
    asyncio.run(main())
