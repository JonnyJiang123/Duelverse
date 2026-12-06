local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_FREE_CHAIN);c:RegisterEffect(e)
 local a=Effect.CreateEffect(c);a:SetType(EFFECT_TYPE_FIELD);a:SetCode(EFFECT_UPDATE_ATTACK);a:SetRange(LOCATION_FZONE);a:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE);a:SetTarget(function(e,c)return c:IsFaceup() and c:IsAttribute(ATTRIBUTE_LIGHT) end);a:SetValue(300);c:RegisterEffect(a)
end
