local s,id=GetID()
function s.initial_effect(c)
 local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_DRAW);e:SetType(EFFECT_TYPE_ACTIVATE);e:SetCode(EVENT_FREE_CHAIN);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
 if chk==0 then return Duel.IsPlayerCanDraw(tp,2) end
 Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,2)
end
function s.operation(e,tp)
 if Duel.Draw(tp,2,REASON_EFFECT)>0 then
  local x=Effect.CreateEffect(e:GetHandler());x:SetType(EFFECT_TYPE_FIELD);x:SetProperty(EFFECT_FLAG_PLAYER_TARGET);x:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON);x:SetTargetRange(1,0);x:SetReset(RESET_PHASE+PHASE_END);Duel.RegisterEffect(x,tp)
 end
end
