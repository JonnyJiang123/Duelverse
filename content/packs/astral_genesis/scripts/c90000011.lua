-- 星界共鸣调律师
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_SINGLE|EFFECT_TYPE_TRIGGER_O);e:SetCode(EVENT_SUMMON_SUCCESS)
    e:SetProperty(EFFECT_FLAG_CARD_TARGET);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.filter(c) return c:IsFaceup() and c:HasLevel() end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
    if chkc then return chkc:IsLocation(LOCATION_MZONE) and s.filter(chkc) end
    if chk==0 then return Duel.IsExistingTarget(s.filter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
    Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP);Duel.SelectTarget(tp,s.filter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp)
    local c=Duel.GetFirstTarget();if not c or not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
    local level=Effect.CreateEffect(e:GetHandler());level:SetType(EFFECT_TYPE_SINGLE);level:SetCode(EFFECT_UPDATE_LEVEL)
    level:SetValue(1);level:SetReset(RESET_EVENT|RESETS_STANDARD|RESET_PHASE|PHASE_END);c:RegisterEffect(level)
end
