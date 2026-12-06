-- 幽影潜行者
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_FIELD);e:SetCode(EFFECT_SPSUMMON_PROC)
    e:SetProperty(EFFECT_FLAG_UNCOPYABLE|EFFECT_FLAG_SPSUM_PARAM);e:SetRange(LOCATION_HAND);e:SetCondition(s.condition)
    e:SetTargetRange(POS_FACEUP_DEFENSE,0);c:RegisterEffect(e)
end
function s.condition(e,c)
    if c==nil then return true end
    local tp=c:GetControler();return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(nil,tp,0,LOCATION_MZONE,1,nil)
end
