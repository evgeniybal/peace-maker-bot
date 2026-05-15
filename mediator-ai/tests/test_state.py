import pytest
from pydantic import ValidationError

from state import NvcData

def test_nvc_has_all_fields():
    nvc = NvcData(facts=["мы поспорили"], feelings=["обида"],
                  needs=["понимание"], wishes=["примириться"])
    assert nvc.hidden_needs == []


def test_nvc_requires_facts():
    with pytest.raises(ValidationError):
        NvcData(feelings=["обида"], needs=["понимание"], wishes=["мир"])
