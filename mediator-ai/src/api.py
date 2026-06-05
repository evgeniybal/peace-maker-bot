import os
import openai
from fastapi import FastAPI, Request
from fastapi.responses import JSONResponse
from pydantic import BaseModel
from agents.coach import get_coach_response
from agents.joint_mediator import get_joint_mediator_response
from agents.session_closer import generate_session_closing
from agents.profile_summarizer import extract_profile_nodes
from agents.project_summarizer import extract_project_nodes
from agents.wiki_linker import link_user_wiki, link_project_wiki, validate_links
from pipeline import run_synthesis
from wiki_writer import WikiWriter, WikiNode, format_catalog
from wiki_maintenance import archive_low_confidence
from log import get_logger

WIKI_BASE_PATH = os.environ.get("WIKI_BASE_PATH", "/data/wikis")

log = get_logger("api")
app = FastAPI(title="Mediator AI")


@app.exception_handler(openai.APIError)
async def openai_error_handler(request: Request, exc: openai.APIError):
    log.error("OpenAI/LLM error on %s: %s: %s",
              request.url.path, type(exc).__name__, exc)
    return JSONResponse(status_code=502,
                        content={"detail": f"LLM error: {type(exc).__name__}: {exc}"})


@app.exception_handler(Exception)
async def unhandled_error_handler(request: Request, exc: Exception):
    # Full traceback to stdout so the failing line is visible in the logs.
    log.exception("Unhandled error on %s: %s: %s",
                  request.url.path, type(exc).__name__, exc)
    return JSONResponse(status_code=500,
                        content={"detail": f"{type(exc).__name__}: {exc}"})


class CoachRequest(BaseModel):
    display_name: str
    dialog: list[dict]
    wiki_context: str = ""
    history_context: str = ""
    gender: str = ""


class SynthesisRequest(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]
    name_a: str = ""
    name_b: str = ""


@app.post("/coach/message")
async def coach_message(req: CoachRequest):
    log.info("coach/message: name=%s, dialog=%d msgs, has_wiki=%s, has_history=%s",
             req.display_name, len(req.dialog), bool(req.wiki_context), bool(req.history_context))
    result = await get_coach_response(
        req.display_name, req.dialog, req.wiki_context, req.history_context, req.gender)
    log.info("coach/message done: is_complete=%s", result.get("is_complete"))
    return result


@app.post("/synthesize")
async def synthesize(req: SynthesisRequest):
    log.info("synthesize: dialog_a=%d msgs, dialog_b=%d msgs, names=%r/%r",
             len(req.dialog_a), len(req.dialog_b), req.name_a, req.name_b)
    result = await run_synthesis(req.dialog_a, req.dialog_b, req.name_a, req.name_b)
    log.info("synthesize done")
    return result


class JointMessageRequest(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]
    shared_report: str
    joint_history: list[dict]
    name_a: str = ""
    name_b: str = ""
    gender_a: str = ""
    gender_b: str = ""


@app.post("/joint/message")
async def joint_message(req: JointMessageRequest):
    log.info("joint/message: history=%d msgs, names=%r/%r",
             len(req.joint_history), req.name_a, req.name_b)
    response = await get_joint_mediator_response(
        req.dialog_a, req.dialog_b, req.shared_report, req.joint_history,
        req.name_a, req.name_b, req.gender_a, req.gender_b,
    )
    log.info("joint/message done: %d chars", len(response or ""))
    return {"response": response}


@app.post("/joint/closing")
async def joint_closing(req: JointMessageRequest):
    log.info("joint/closing: history=%d msgs, names=%r/%r",
             len(req.joint_history), req.name_a, req.name_b)
    closing = await generate_session_closing(
        req.dialog_a, req.dialog_b, req.shared_report, req.joint_history,
        req.name_a, req.name_b, req.gender_a, req.gender_b,
    )
    log.info("joint/closing done: %d chars", len(closing or ""))
    return {"closing": closing}


class WikiParticipant(BaseModel):
    user_id: str
    display_name: str
    personal_summary: str


class WikiUpdateRequest(BaseModel):
    relationship_id: str
    round_number: int
    participants: list[WikiParticipant]
    shared_report: str
    name_a: str = ""
    name_b: str = ""


@app.post("/wiki/update-session")
async def wiki_update_session(req: WikiUpdateRequest):
    writer = WikiWriter(WIKI_BASE_PATH)
    total_written = 0
    round_filename = f"раунд-{req.round_number:02d}"

    # ---- PROJECT: pass 1 — extraction with memory ----
    project_catalog = writer.list_catalog("project", req.relationship_id)
    project_nodes = await extract_project_nodes(
        shared_report=req.shared_report,
        name_a=req.name_a,
        name_b=req.name_b,
        round_number=req.round_number,
        existing_catalog=format_catalog(project_catalog),
    )
    for node in project_nodes:
        node.owner_id = req.relationship_id
        writer.write(node)
    total_written += len(project_nodes)

    # Round hub placeholder (body refined by the linker below).
    round_node = WikiNode(
        owner_type="project",
        owner_id=req.relationship_id,
        folder="раунды",
        filename=f"{round_filename}.md",
        title=f"Раунд {req.round_number}",
        node_type="round",
        tags=["раунд", f"раунд-{req.round_number}"],
        confidence=1.0,
        body=req.shared_report[:500],
    )
    writer.write(round_node)
    total_written += 1
    archive_low_confidence(writer, "project", req.relationship_id)

    # ---- PROJECT: pass 2 — linker ----
    project_catalog = writer.list_catalog("project", req.relationship_id)
    project_valid = {e["filename_no_ext"] for e in project_catalog}
    project_folders = {e["filename_no_ext"]: e["folder"] for e in project_catalog}
    try:
        round_body, project_links = await link_project_wiki(
            format_catalog(project_catalog), req.round_number)
        project_links = validate_links(project_links, project_valid)
        if round_body:
            round_node.body = round_body
            round_node.links = project_links.pop(round_filename, [])
            writer.write(round_node)
        for source, targets in project_links.items():
            writer.update_links("project", req.relationship_id,
                                project_folders[source], f"{source}.md", targets)
    except Exception:
        log.exception("project linker failed for rel=%s — links skipped", req.relationship_id)

    project_round_stems = sorted(
        e["filename_no_ext"] for e in writer.list_catalog("project", req.relationship_id)
        if e["folder"] == "раунды"
    )

    # ---- USERS: per participant, pass 1 + pass 2 ----
    for participant in req.participants:
        user_catalog = writer.list_catalog("user", participant.user_id)
        nodes = await extract_profile_nodes(
            display_name=participant.display_name,
            personal_summary=participant.personal_summary,
            round_number=req.round_number,
            existing_catalog=format_catalog(user_catalog),
        )
        for node in nodes:
            node.owner_id = participant.user_id
            writer.write(node)
        total_written += len(nodes)
        archive_low_confidence(writer, "user", participant.user_id)

        user_catalog = writer.list_catalog("user", participant.user_id)
        leaf_stems = [e["filename_no_ext"] for e in user_catalog
                      if e["filename_no_ext"] != "персона"]
        user_folders = {e["filename_no_ext"]: e["folder"] for e in user_catalog}
        # Personal nodes may also link to shared round hubs (cross-level, personal side only).
        user_valid = set(leaf_stems) | set(project_round_stems)
        try:
            persona_body, user_links = await link_user_wiki(
                format_catalog([e for e in user_catalog
                                if e["filename_no_ext"] != "персона"]),
                project_round_stems,
            )
            user_links = validate_links(user_links, user_valid)
            if persona_body:
                writer.write(WikiNode(
                    owner_type="user",
                    owner_id=participant.user_id,
                    folder="",
                    filename="персона.md",
                    title=participant.display_name,
                    node_type="persona",
                    tags=["персона"],
                    confidence=1.0,
                    body=persona_body,
                    links=leaf_stems,
                ))
                total_written += 1
            for source, targets in user_links.items():
                if source not in user_folders:
                    continue
                writer.update_links("user", participant.user_id,
                                    user_folders[source], f"{source}.md", targets)
        except Exception:
            log.exception("user linker failed for user=%s — links skipped", participant.user_id)

    log.info("wiki_update_session: rel=%s round=%d nodes_written=%d",
             req.relationship_id, req.round_number, total_written)
    return {"nodes_written": total_written}


class WikiContextRequest(BaseModel):
    user_id: str
    relationship_id: str = ""


@app.post("/wiki/context")
async def wiki_context(req: WikiContextRequest):
    writer = WikiWriter(WIKI_BASE_PATH)

    profile_nodes = writer.read_all("user", req.user_id)
    persona_nodes = [n for n in profile_nodes if n["path"].endswith("/персона.md")]
    other_nodes = [n for n in profile_nodes if not n["path"].endswith("/персона.md")]
    wiki_context_str = _format_nodes_for_llm(persona_nodes + other_nodes)

    history_parts: list[str] = []
    if req.relationship_id:
        all_project_nodes = writer.read_all("project", req.relationship_id)
        round_nodes = [n for n in all_project_nodes if "/раунды/" in n["path"]]
        history_parts = [_strip_frontmatter(n["content"]) for n in round_nodes]
    history_context_str = "\n\n".join(history_parts)

    return {
        "wiki_context": wiki_context_str,
        "history_context": history_context_str,
    }


def _format_nodes_for_llm(nodes: list[dict]) -> str:
    return "\n\n".join(_strip_frontmatter(n["content"]) for n in nodes)


def _strip_frontmatter(content: str) -> str:
    lines = content.splitlines()
    if not lines or lines[0].strip() != "---":
        return content
    try:
        end = lines.index("---", 1)
        return "\n".join(lines[end + 1:]).strip()
    except ValueError:
        return content


@app.get("/health")
async def health():
    return {"status": "ok"}
