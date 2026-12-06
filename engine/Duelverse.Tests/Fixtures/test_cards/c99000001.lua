-- Test-only effect: repeatedly destroy the allied guardian.
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_DESTROY);e:SetType(EFFECT_TYPE_IGNITION)
    e:SetProperty(EFFECT_FLAG_CARD_TARGET);e:SetRange(LOCATION_MZONE);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.filter(c) return c:IsCode(90000004) end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
    if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_MZONE) and s.filter(chkc) end
    if chk==0 then return Duel.IsExistingTarget(s.filter,tp,LOCATION_MZONE,0,1,nil) end
    local g=Duel.SelectTarget(tp,s.filter,tp,LOCATION_MZONE,0,1,1,nil);Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp)
    local c=Duel.GetFirstTarget();if c and c:IsRelateToEffect(e) then Duel.Destroy(c,REASON_EFFECT) end
end
