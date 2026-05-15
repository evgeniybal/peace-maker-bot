from pydantic import BaseModel


class NvcData(BaseModel):
    facts: list[str]
    feelings: list[str]
    needs: list[str]
    wishes: list[str]
    hidden_needs: list[str] = []


class SynthesisInput(BaseModel):
    dialog_a: list[dict]
    dialog_b: list[dict]


class SynthesisOutput(BaseModel):
    report_a: str
    report_b: str
    shared_report: str
    common_themes_json: str
