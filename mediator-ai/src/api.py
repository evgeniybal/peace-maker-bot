import openai
from fastapi import FastAPI, Request
from fastapi.responses import JSONResponse
from pydantic import BaseModel
from agents.coach import get_coach_response
from agents.joint_mediator import get_joint_mediator_response
from agents.session_closer import generate_session_closing
from pipeline import run_synthesis
from log import get_logger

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


class SynthesisRequest(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]
    name_a: str = ""
    name_b: str = ""


@app.post("/coach/message")
async def coach_message(req: CoachRequest):
    log.info("coach/message: name=%s, dialog=%d msgs", req.display_name, len(req.dialog))
    result = await get_coach_response(req.display_name, req.dialog)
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


@app.post("/joint/message")
async def joint_message(req: JointMessageRequest):
    log.info("joint/message: history=%d msgs, names=%r/%r",
             len(req.joint_history), req.name_a, req.name_b)
    response = await get_joint_mediator_response(
        req.dialog_a, req.dialog_b, req.shared_report, req.joint_history,
        req.name_a, req.name_b,
    )
    log.info("joint/message done: %d chars", len(response or ""))
    return {"response": response}


@app.post("/joint/closing")
async def joint_closing(req: JointMessageRequest):
    log.info("joint/closing: history=%d msgs, names=%r/%r",
             len(req.joint_history), req.name_a, req.name_b)
    closing = await generate_session_closing(
        req.dialog_a, req.dialog_b, req.shared_report, req.joint_history,
        req.name_a, req.name_b,
    )
    log.info("joint/closing done: %d chars", len(closing or ""))
    return {"closing": closing}


@app.get("/health")
async def health():
    return {"status": "ok"}
