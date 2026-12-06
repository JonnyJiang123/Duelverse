-- 暗影噬魂猎犬
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_SINGLE|EFFECT_TYPE_CONTINUOUS);e:SetCode(EVENT_ATTACK_ANNOUNCE)
    e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp)
    local boost=Effect.CreateEffect(e:GetHandler());boost:SetType(EFFECT_TYPE_SINGLE);boost:SetCode(EFFECT_UPDATE_ATTACK)
    boost:SetValue(300);boost:SetReset(RESET_EVENT|RESETS_STANDARD|RESET_PHASE|PHASE_DAMAGE|PHASE_END);e:GetHandler():RegisterEffect(boost)
end
