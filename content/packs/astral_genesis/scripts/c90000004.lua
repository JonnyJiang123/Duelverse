-- 星界圣盾卫士
local s,id=GetID()
function s.initial_effect(c)
    for _,event in ipairs({EVENT_SUMMON_SUCCESS,EVENT_SPSUMMON_SUCCESS}) do
        local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_SINGLE|EFFECT_TYPE_TRIGGER_O);e:SetCode(event)
        e:SetOperation(s.operation);c:RegisterEffect(e)
    end
end
function s.operation(e,tp,eg,ep,ev,re,r,rp)
    local shield=Effect.CreateEffect(e:GetHandler());shield:SetType(EFFECT_TYPE_FIELD);shield:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
    shield:SetTargetRange(LOCATION_MZONE,0);shield:SetValue(s.protect);shield:SetReset(RESET_PHASE|PHASE_END);Duel.RegisterEffect(shield,tp)
end
function s.protect(e,re,r,rp) if (r&REASON_EFFECT)~=0 then return 1 end return 0 end
